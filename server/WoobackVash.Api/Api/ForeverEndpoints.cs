using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WoobackVash.Api.Auth;
using WoobackVash.Api.Data;
using WoobackVash.Api.Models;
using WoobackVash.Api.Services;

namespace WoobackVash.Api.Api;

/// <summary>
/// WoW: Forever's guild roster, behind <c>forever-roster.html</c> (every member) and
/// <c>forever-teams.html</c> (officers, assigning characters to the Iron and Storm raid teams).
///
/// The roster itself is Blizzard's, fetched live through <see cref="BlizzardService"/>; what the
/// guild adds on top lives in <see cref="ForeverCharacter"/>, joined on the character's
/// <c>name-surname</c> slug: who a character belongs to, and its team and role. Nothing here
/// touches the TBC <see cref="Character"/> table.
///
/// Members read the roster with each character's owner, claim their own characters and let go
/// of them. Teams and roles are <b>officers only</b> for now: no member route returns them, and
/// only officers can set them or link a character to someone else.
/// </summary>
public static class ForeverEndpoints
{
    /// <summary>Officer edit of one character: all three fields are replaced, null clearing.</summary>
    public record ForeverCharacterInput(string? Team, string? Role, string? OwnerUid);

    private static readonly string[] Teams = ["iron", "iron-bench", "storm", "storm-bench"];
    private static readonly string[] Roles = ["tank", "healer", "dps"];

    // The launch poll questions the officer page shows beside a linked character.
    private static readonly string[] PollChoices = ["class", "spec", "offspec", "group"];

    public static void MapForeverEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/forever");

        // The guild roster, highest rank first then by level, each character with its owner's
        // name and whether it is the caller's. ?refresh=1 skips the cache for an officer and is
        // ignored for anyone else, so a page left refreshing can't spend the shared rate limit.
        group.MapGet("/roster", async (HttpContext ctx, SessionTokenService tokens, BlizzardService blizzard) =>
        {
            var (session, error) = ctx.RequireSession(tokens);
            if (error is not null) return error;

            var force = session!.Officer && ctx.Request.Query["refresh"] == "1";
            var (status, roster, blizzErr) = await blizzard.GetForeverGuildRosterAsync(force);
            if (roster is null) return BlizzardError(status, blizzErr);

            // The roster still reads without the database, configured or reachable; it just
            // has no owners.
            var db = ctx.RequestServices.GetService<AppDbContext>();
            var owners = new Dictionary<string, string>();
            var names = new Dictionary<string, string>();
            var persistence = db is not null;
            if (db is not null)
            {
                try
                {
                    owners = await db.ForeverCharacters.AsNoTracking()
                        .Where(c => c.OwnerUid != null)
                        .ToDictionaryAsync(c => c.Slug, c => c.OwnerUid!);
                    names = await PeopleNames(db, owners.Values.Distinct().ToList());
                }
                catch (Exception ex)
                {
                    ctx.RequestServices.GetRequiredService<ILogger<AppDbContext>>()
                        .LogWarning(ex, "Forever roster: owners unavailable");
                    owners.Clear();
                    names.Clear();
                    persistence = false;
                }
            }

            return Results.Json(new
            {
                persistence,
                members = roster
                    .OrderBy(m => m.Rank).ThenByDescending(m => m.Level).ThenBy(m => m.Name)
                    .Select(m =>
                    {
                        owners.TryGetValue(m.Slug, out var uid);
                        return new
                        {
                            name = m.Name,
                            surname = m.Surname,
                            slug = m.Slug,
                            rank = m.Rank,
                            level = m.Level,
                            @class = WowClass.Name(m.ClassId),
                            raceId = m.RaceId,
                            owner = uid is null ? null : names.GetValueOrDefault(uid, "A member"),
                            mine = uid is not null && uid == session.Uid
                        };
                    })
            });
        });

        // A character's equipped gear by its name-surname slug, in the PlayerGear shape the
        // TBC character sheet already renders.
        group.MapGet("/character/{slug}/equipment", async (
            string slug, HttpContext ctx, SessionTokenService tokens, BlizzardService blizzard) =>
        {
            var (_, error) = ctx.RequireSession(tokens);
            if (error is not null) return error;

            var (status, gear, blizzErr) = await blizzard.GetForeverCharacterEquipmentAsync(slug);
            return gear is null ? BlizzardError(status, blizzErr) : Results.Json(gear);
        });

        // "That's me": claim a roster character as the caller's own. Only a character on the
        // guild roster can be claimed, and only while nobody else holds it; a dispute is an
        // officer's to settle, from the teams page.
        group.MapPost("/characters/{slug}/claim", async (
            string slug, HttpContext ctx, SessionTokenService tokens, BlizzardService blizzard) =>
        {
            var (session, error) = ctx.RequireSession(tokens);
            if (error is not null) return error;
            var db = ctx.RequestServices.GetService<AppDbContext>();
            if (db is null) return DbUnavailable();

            var (status, roster, blizzErr) = await blizzard.GetForeverGuildRosterAsync();
            if (roster is null) return BlizzardError(status, blizzErr);
            slug = (slug ?? "").Trim().ToLowerInvariant();
            var rm = roster.FirstOrDefault(m => m.Slug == slug);
            if (rm is null) return NotFound("That character isn't on the guild roster.");

            var row = await db.ForeverCharacters.FirstOrDefaultAsync(c => c.Slug == slug);
            if (row?.OwnerUid is not null && row.OwnerUid != session!.Uid)
                return Results.Json(new
                {
                    error = "claimed",
                    detail = "Someone else has already claimed this character. Ask an officer if it's yours."
                }, statusCode: 409);

            if (row is null)
            {
                row = new ForeverCharacter { Slug = slug };
                db.ForeverCharacters.Add(row);
            }
            row.Name = rm.Name;
            row.Surname = rm.Surname;
            if (row.OwnerUid is null) row.ClaimedAt = DateTimeOffset.UtcNow;
            row.OwnerUid = session!.Uid;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            return Results.Json(new { ok = true });
        });

        // Let go of a claim: the owner's own, or anyone's for an officer. The team and role
        // stay — they are about the character, not who plays it.
        group.MapDelete("/characters/{slug}/claim", async (
            string slug, HttpContext ctx, SessionTokenService tokens) =>
        {
            var (session, error) = ctx.RequireSession(tokens);
            if (error is not null) return error;
            var db = ctx.RequestServices.GetService<AppDbContext>();
            if (db is null) return DbUnavailable();

            slug = (slug ?? "").Trim().ToLowerInvariant();
            var row = await db.ForeverCharacters.FirstOrDefaultAsync(c => c.Slug == slug);
            if (row?.OwnerUid is null) return Results.Json(new { ok = true });
            if (row.OwnerUid != session!.Uid && !session.Officer)
                return Results.Json(new { error = "forbidden", detail = "That isn't your character." }, statusCode: 403);

            row.OwnerUid = null;
            row.ClaimedAt = null;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            return Results.Json(new { ok = true });
        });

        // Officers: everything the teams page needs in one call. Every roster character, plus
        // any stored one that has left the roster but is still claimed or on a team (onRoster
        // false), with its owner, team and role; and everyone a character can be linked to —
        // every member who has signed in or been imported, and every launch poll respondent —
        // with their poll answers, which is what the page balances the teams against.
        group.MapGet("/teams", async (HttpContext ctx, SessionTokenService tokens, BlizzardService blizzard) =>
        {
            var (_, error) = ctx.RequireOfficer(tokens);
            if (error is not null) return error;
            var db = ctx.RequestServices.GetService<AppDbContext>();
            if (db is null) return DbUnavailable();

            var force = ctx.Request.Query["refresh"] == "1";
            var (status, roster, blizzErr) = await blizzard.GetForeverGuildRosterAsync(force);
            if (roster is null) return BlizzardError(status, blizzErr);

            var rows = await db.ForeverCharacters.AsNoTracking().ToDictionaryAsync(c => c.Slug);
            var onRoster = roster.Select(m => m.Slug).ToHashSet();

            var characters = roster.Select(m =>
            {
                rows.TryGetValue(m.Slug, out var r);
                return new
                {
                    slug = m.Slug, name = m.Name, surname = m.Surname,
                    level = (int?)m.Level, @class = WowClass.Name(m.ClassId), rank = (int?)m.Rank,
                    onRoster = true,
                    ownerUid = r?.OwnerUid, team = r?.Team, role = r?.Role
                };
            }).Concat(rows.Values
                .Where(r => !onRoster.Contains(r.Slug) && (r.OwnerUid is not null || r.Team is not null))
                .Select(r => new
                {
                    slug = r.Slug, name = r.Name, surname = r.Surname,
                    level = (int?)null, @class = (string?)null, rank = (int?)null,
                    onRoster = false,
                    ownerUid = r.OwnerUid, team = r.Team, role = r.Role
                }))
                .ToList();

            var polls = await db.LaunchPollResponses.AsNoTracking().ToListAsync();
            var members = await db.Members.AsNoTracking()
                .Select(m => new { m.DiscordUserId, m.Nickname, m.DisplayName, m.DiscordUsername })
                .ToListAsync();

            var people = new Dictionary<string, (string Name, object? Poll)>();
            foreach (var m in members)
                people[m.DiscordUserId] = (m.Nickname ?? m.DisplayName ?? m.DiscordUsername ?? "Member", null);
            foreach (var p in polls)
            {
                var choices = Parse<Dictionary<string, List<string>>>(p.Choices);
                var text = Parse<Dictionary<string, string>>(p.Text);
                var poll = PollChoices.ToDictionary(id => id,
                    id => choices.TryGetValue(id, out var v) ? v.FirstOrDefault() : null);
                var answers = new
                {
                    @class = poll["class"], spec = poll["spec"], offspec = poll["offspec"], group = poll["group"],
                    charName = text.GetValueOrDefault("charName")
                };
                var name = people.TryGetValue(p.Uid, out var known) ? known.Name : p.Name;
                people[p.Uid] = (name, answers);
            }

            return Results.Json(new
            {
                characters,
                people = people
                    .Select(kv => new { uid = kv.Key, name = kv.Value.Name, poll = kv.Value.Poll })
                    .OrderBy(p => p.name, StringComparer.OrdinalIgnoreCase)
            });
        });

        // Officers: set a character's team, role and owner in one go. Each field is replaced;
        // null clears it. The character must be on the roster or already stored.
        group.MapPut("/characters/{slug}", async (
            string slug, ForeverCharacterInput input, HttpContext ctx, SessionTokenService tokens,
            BlizzardService blizzard) =>
        {
            var (_, error) = ctx.RequireOfficer(tokens);
            if (error is not null) return error;
            var db = ctx.RequestServices.GetService<AppDbContext>();
            if (db is null) return DbUnavailable();

            var team = Blank(input.Team);
            var role = Blank(input.Role);
            var owner = Blank(input.OwnerUid);
            if (team is not null && !Teams.Contains(team)) return BadRequest("Unknown team.");
            if (role is not null && !Roles.Contains(role)) return BadRequest("Unknown role.");
            if (owner is not null &&
                !await db.Members.AnyAsync(m => m.DiscordUserId == owner) &&
                !await db.LaunchPollResponses.AnyAsync(p => p.Uid == owner))
                return BadRequest("No member with that Discord id.");

            slug = (slug ?? "").Trim().ToLowerInvariant();
            var row = await db.ForeverCharacters.FirstOrDefaultAsync(c => c.Slug == slug);
            if (row is null)
            {
                var (status, roster, blizzErr) = await blizzard.GetForeverGuildRosterAsync();
                if (roster is null) return BlizzardError(status, blizzErr);
                var rm = roster.FirstOrDefault(m => m.Slug == slug);
                if (rm is null) return NotFound("That character isn't on the guild roster.");
                row = new ForeverCharacter { Slug = slug, Name = rm.Name, Surname = rm.Surname };
                db.ForeverCharacters.Add(row);
            }

            if (owner != row.OwnerUid) row.ClaimedAt = owner is null ? null : DateTimeOffset.UtcNow;
            row.OwnerUid = owner;
            row.Team = team;
            row.Role = role;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            return Results.Json(new { slug = row.Slug, ownerUid = row.OwnerUid, team = row.Team, role = row.Role });
        });
    }

    /// <summary>Discord id → the name the guild knows them by: server nickname, then display
    /// name, then username, then the name they last answered the launch poll under.</summary>
    private static async Task<Dictionary<string, string>> PeopleNames(AppDbContext db, List<string> uids)
    {
        var names = new Dictionary<string, string>();
        if (uids.Count == 0) return names;
        foreach (var p in await db.LaunchPollResponses.AsNoTracking()
                     .Where(p => uids.Contains(p.Uid)).Select(p => new { p.Uid, p.Name }).ToListAsync())
            names[p.Uid] = p.Name;
        foreach (var m in await db.Members.AsNoTracking()
                     .Where(m => uids.Contains(m.DiscordUserId))
                     .Select(m => new { m.DiscordUserId, m.Nickname, m.DisplayName, m.DiscordUsername })
                     .ToListAsync())
            names[m.DiscordUserId] = m.Nickname ?? m.DisplayName ?? m.DiscordUsername ?? "A member";
        return names;
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().ToLowerInvariant();

    private static T Parse<T>(string json) where T : new()
    {
        try { return JsonSerializer.Deserialize<T>(json) ?? new T(); }
        catch { return new T(); }
    }

    private static IResult BlizzardError(int status, string? detail) =>
        Results.Json(new
        {
            error = status switch { 400 => "bad_request", 404 => "not_found", _ => "blizzard" },
            detail = detail ?? "Blizzard request failed."
        }, statusCode: status);

    private static IResult BadRequest(string detail) =>
        Results.Json(new { error = "bad_request", detail }, statusCode: 400);

    private static IResult NotFound(string detail) =>
        Results.Json(new { error = "not_found", detail }, statusCode: 404);

    private static IResult DbUnavailable() =>
        Results.Json(new { error = "unavailable", detail = "Persistence is not configured." }, statusCode: 503);
}
