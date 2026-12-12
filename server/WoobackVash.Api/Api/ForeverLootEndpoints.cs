using Microsoft.EntityFrameworkCore;
using WoobackVash.Api.Auth;
using WoobackVash.Api.Data;
using WoobackVash.Api.Models;
using WoobackVash.Api.Services;
using static WoobackVash.Api.Api.RaidLogEndpoints;

namespace WoobackVash.Api.Api;

/// <summary>
/// The WoW: Forever loot log behind <c>forever-loot.html</c> and the won/rolled lists on
/// <c>forever-roster.html</c>: the TBC loot log (<see cref="RaidLogEndpoints"/>) rebuilt on its
/// own tables, <see cref="ForeverLootAward"/> and <see cref="ForeverLootRoll"/>, so nothing here
/// reads or writes the TBC <see cref="Character"/> roster or its loot.
///
/// Reading is any signed-in member's; importing, adding and deleting are <b>officers only</b>.
///
/// Names are matched to the Forever guild roster (Blizzard's, live) rather than created as
/// characters: an export's <c>Name-Realm</c>, a <c>Name Surname</c> or a bare first name that only
/// one roster character carries all resolve to that character's slug. Anything else is kept by
/// name with no slug, and every later import has another go at it.
/// </summary>
public static class ForeverLootEndpoints
{
    /// <summary>A hand-typed award. <c>WinnerSlug</c> (picked from the roster) wins over
    /// <c>WinnerName</c>; neither is needed when <c>Disenchanted</c>.</summary>
    public record ForeverLootInput(
        string? ItemName, long? ItemId, string? WinnerSlug, string? WinnerName,
        bool Disenchanted, string? Note, DateTimeOffset? AwardedAt);

    public static void MapForeverLootEndpoints(this IEndpointRouteBuilder app)
    {
        var loot = app.MapGroup("/api/forever/loot");

        // Every award newest first, with its bids, for any signed-in member. A resolved winner
        // or bidder carries the roster's name, surname and class; when Blizzard can't be reached
        // the list still reads, by the names the awards were recorded under.
        loot.MapGet("", async (HttpContext ctx, SessionTokenService tokens, BlizzardService blizzard) =>
        {
            var (_, error) = ctx.RequireSession(tokens);
            if (error is not null) return error;
            var db = ctx.RequestServices.GetService<AppDbContext>();
            if (db is null) return DbUnavailable();

            var awards = await db.ForeverLootAwards.AsNoTracking()
                .Include(a => a.Rolls)
                .OrderByDescending(a => a.AwardedAt)
                .ToListAsync();

            var (_, roster, _) = await blizzard.GetForeverGuildRosterAsync();
            var bySlug = (roster ?? new List<BlizzardService.ForeverRosterMember>()).ToDictionary(m => m.Slug);
            string Display(string? slug, string? raw) =>
                slug is not null && bySlug.TryGetValue(slug, out var m) ? $"{m.Name} {m.Surname}".Trim() : raw ?? "";
            string? Cls(string? slug, string? fallback) =>
                slug is not null && bySlug.TryGetValue(slug, out var m) ? WowClass.Name(m.ClassId) ?? fallback : fallback;

            return Results.Json(awards.Select(a => new
            {
                id = a.Id,
                itemName = a.ItemName,
                itemId = a.ItemId,
                note = a.Note,
                disenchanted = a.Disenchanted,
                winner = a.Disenchanted ? null : Display(a.WinnerSlug, a.WinnerName),
                winnerSlug = a.WinnerSlug,
                winnerClass = Cls(a.WinnerSlug, a.WinnerClass),
                offSpec = a.OffSpec,
                awardedBy = a.AwardedBy,
                awardedAt = a.AwardedAt,
                rolls = a.Rolls
                    .OrderByDescending(r => r.Amount)
                    .Select(r => new
                    {
                        player = Display(r.PlayerSlug, r.PlayerName),
                        playerSlug = r.PlayerSlug,
                        cls = Cls(r.PlayerSlug, r.Class),
                        amount = r.Amount,
                        classification = r.Classification,
                        priority = r.Priority
                    })
            }));
        });

        // Officers: one award by hand, for an item the export missed or a night without Gargul.
        loot.MapPost("", async (HttpContext ctx, SessionTokenService tokens, BlizzardService blizzard, ForeverLootInput input) =>
        {
            var (session, error) = ctx.RequireOfficer(tokens);
            if (error is not null) return error;
            var db = ctx.RequestServices.GetService<AppDbContext>();
            if (db is null) return DbUnavailable();

            var item = input.ItemName?.Trim();
            if (string.IsNullOrEmpty(item)) return BadRequest("An item name is required.");
            if (item.StartsWith('[') && item.EndsWith(']') && item.Length > 2) item = item[1..^1].Trim();

            var award = new ForeverLootAward
            {
                ItemName = Clip(item, 200)!,
                ItemId = input.ItemId is > 0 ? input.ItemId : null,
                Note = Clip(Blank(input.Note), 500),
                Disenchanted = input.Disenchanted,
                EnteredByUid = session!.Uid,
                AwardedAt = input.AwardedAt ?? DateTimeOffset.UtcNow
            };

            if (!input.Disenchanted)
            {
                var (_, roster, _) = await blizzard.GetForeverGuildRosterAsync();
                var resolver = new NameResolver(roster);
                var slug = Blank(input.WinnerSlug)?.ToLowerInvariant();
                if (slug is not null)
                {
                    var m = resolver.BySlug(slug);
                    if (m is null) return BadRequest("That character isn't on the guild roster.");
                    award.WinnerSlug = m.Slug;
                    award.WinnerName = $"{m.Name} {m.Surname}".Trim();
                    award.WinnerClass = WowClass.Name(m.ClassId);
                }
                else
                {
                    var name = Blank(input.WinnerName);
                    if (name is null) return BadRequest("Pick who won it, or mark it disenchanted.");
                    award.WinnerName = Clip(name, 64);
                    var m = resolver.Resolve(name);
                    award.WinnerSlug = m?.Slug;
                    award.WinnerClass = m is null ? null : WowClass.Name(m.ClassId);
                }
            }

            db.ForeverLootAwards.Add(award);
            await db.SaveChangesAsync();
            return Results.Json(new { id = award.Id, winnerSlug = award.WinnerSlug }, statusCode: 201);
        });

        loot.MapDelete("/{id:guid}", async (HttpContext ctx, SessionTokenService tokens, Guid id) =>
        {
            var (_, error) = ctx.RequireOfficer(tokens);
            if (error is not null) return error;
            var db = ctx.RequestServices.GetService<AppDbContext>();
            if (db is null) return DbUnavailable();

            var award = await db.ForeverLootAwards.FirstOrDefaultAsync(a => a.Id == id);
            if (award is null) return Results.Json(new { error = "not_found" }, statusCode: 404);
            db.ForeverLootAwards.Remove(award);  // its rolls cascade
            await db.SaveChangesAsync();
            return Results.Json(new { ok = true });
        });

        // Officers: a Gargul "Detailed (JSON)" export, the same payload the TBC log takes. Each
        // award is stored with its bids; one already recorded (Gargul's checksum) is skipped, so
        // pasting a night twice is harmless. Names that wouldn't resolve before get another try.
        loot.MapPost("/import", async (HttpContext ctx, SessionTokenService tokens, BlizzardService blizzard, GargulImportInput input) =>
        {
            var (session, error) = ctx.RequireOfficer(tokens);
            if (error is not null) return error;
            var db = ctx.RequestServices.GetService<AppDbContext>();
            if (db is null) return DbUnavailable();

            var awards = input.Items;
            if (awards is null || awards.Count == 0)
                return BadRequest("No Gargul awards found in the payload.");

            var (_, roster, rosterErr) = await blizzard.GetForeverGuildRosterAsync();
            var resolver = new NameResolver(roster);

            var incoming = awards.Where(a => !string.IsNullOrWhiteSpace(a.Checksum))
                                 .Select(a => a.Checksum!).Distinct().ToList();
            var seen = (await db.ForeverLootAwards
                    .Where(l => l.Checksum != null && incoming.Contains(l.Checksum))
                    .Select(l => l.Checksum!)
                    .ToListAsync())
                .ToHashSet();

            int imported = 0, skipped = 0, disenchants = 0, rollsRecorded = 0;
            var unmatched = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var a in awards)
            {
                if (!string.IsNullOrWhiteSpace(a.Checksum) && !seen.Add(a.Checksum!))
                {
                    skipped++;
                    continue;
                }

                var isDe = string.Equals(a.AwardedTo, "|de|", StringComparison.OrdinalIgnoreCase);
                if (isDe) disenchants++;
                var at = a.Timestamp > 0 ? DateTimeOffset.FromUnixTimeSeconds(a.Timestamp) : DateTimeOffset.UtcNow;

                var award = new ForeverLootAward
                {
                    ItemName = Clip(StripItemLink(a.ItemLink) ?? (a.ItemID is > 0 ? $"Item {a.ItemID}" : "Unknown item"), 200)!,
                    ItemId = a.ItemID is > 0 ? a.ItemID : null,
                    Disenchanted = isDe,
                    AwardedBy = Clip(Blank(a.AwardedBy), 64),
                    EnteredByUid = session!.Uid,
                    Checksum = Clip(Blank(a.Checksum), 128),
                    OffSpec = a.OS, SoftReserve = a.SR, Tmb = a.TMB, Wishlist = a.WL, PlusOne = a.PL,
                    AwardedAt = at
                };

                if (!isDe && !string.IsNullOrWhiteSpace(a.AwardedTo))
                {
                    award.WinnerName = Clip(a.AwardedTo.Trim(), 64);
                    var m = resolver.Resolve(a.AwardedTo);
                    award.WinnerSlug = m?.Slug;
                    award.WinnerClass = m is not null ? WowClass.Name(m.ClassId) : WowClass.Name(a.WinnerClass);
                    if (m is null) unmatched.Add(award.WinnerName!);
                }

                foreach (var r in a.Rolls ?? Enumerable.Empty<GargulRoll>())
                {
                    if (string.IsNullOrWhiteSpace(r.Player)) continue;
                    var m = resolver.Resolve(r.Player);
                    if (m is null) unmatched.Add(r.Player.Trim());
                    award.Rolls.Add(new ForeverLootRoll
                    {
                        PlayerName = Clip(r.Player.Trim(), 64)!,
                        PlayerSlug = m?.Slug,
                        Class = Clip(Blank(r.Class)?.ToLowerInvariant(), 24),
                        Amount = r.Amount,
                        Classification = Clip(Blank(r.Classification), 16),
                        Priority = r.Priority,
                        PlusOneState = r.PlusOneState,
                        RolledAt = r.Time > 0 ? DateTimeOffset.FromUnixTimeSeconds(r.Time) : at
                    });
                    rollsRecorded++;
                }

                db.ForeverLootAwards.Add(award);
                imported++;
            }

            var relinked = roster is null ? 0 : await Relink(db, resolver);
            await db.SaveChangesAsync();

            return Results.Json(new
            {
                imported, skipped, disenchants, rollsRecorded, relinked,
                unmatched = unmatched.ToList(),
                // The import never fails on Blizzard; it just can't match anyone this time.
                rosterError = roster is null ? (rosterErr ?? "The guild roster couldn't be read.") : null
            });
        });
    }

    // Retry the stored awards and bids that never resolved: the character may have joined the
    // guild, or reached level 10 and so the roster, since. Returns how many rows it linked.
    private static async Task<int> Relink(AppDbContext db, NameResolver resolver)
    {
        var count = 0;
        foreach (var a in await db.ForeverLootAwards
                     .Where(a => a.WinnerSlug == null && a.WinnerName != null && !a.Disenchanted).ToListAsync())
        {
            var m = resolver.Resolve(a.WinnerName!);
            if (m is null) continue;
            a.WinnerSlug = m.Slug;
            a.WinnerClass ??= WowClass.Name(m.ClassId);
            count++;
        }
        foreach (var r in await db.ForeverLootRolls.Where(r => r.PlayerSlug == null).ToListAsync())
        {
            var m = resolver.Resolve(r.PlayerName);
            if (m is null) continue;
            r.PlayerSlug = m.Slug;
            count++;
        }
        return count;
    }

    /// <summary>
    /// Matches a name from an export or a form to one Forever roster character. Tried in order:
    /// the whole thing as a slug (<c>Name-Surname</c> or <c>Name Surname</c>), then its first word
    /// (before a hyphen or space, so Gargul's <c>Name-Realm</c> works) as a first name that exactly
    /// one roster character has. Two characters sharing a first name match neither — a wrong
    /// winner is worse than an unlinked one.
    /// </summary>
    private sealed class NameResolver
    {
        private readonly Dictionary<string, BlizzardService.ForeverRosterMember> _bySlug = new();
        private readonly Dictionary<string, BlizzardService.ForeverRosterMember?> _byFirst = new();

        public NameResolver(List<BlizzardService.ForeverRosterMember>? roster)
        {
            foreach (var m in roster ?? new List<BlizzardService.ForeverRosterMember>())
            {
                _bySlug[m.Slug] = m;
                var first = m.Name.Trim().ToLowerInvariant();
                // A second character with the same first name makes the name ambiguous: null.
                _byFirst[first] = _byFirst.ContainsKey(first) ? null : m;
            }
        }

        public BlizzardService.ForeverRosterMember? BySlug(string slug) => _bySlug.GetValueOrDefault(slug);

        public BlizzardService.ForeverRosterMember? Resolve(string raw)
        {
            var s = raw.Trim().ToLowerInvariant();
            if (s.Length == 0) return null;
            var asSlug = string.Join('-', s.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            if (_bySlug.TryGetValue(asSlug, out var exact)) return exact;
            var first = s.Split('-', ' ')[0];
            return _byFirst.GetValueOrDefault(first);
        }
    }

    // Gargul's itemLink is a bracketed name, e.g. "[Hand of Ragnaros]".
    private static string? StripItemLink(string? link)
    {
        var s = link?.Trim();
        if (string.IsNullOrEmpty(s)) return null;
        if (s.StartsWith('[') && s.EndsWith(']') && s.Length >= 2) s = s[1..^1];
        return Blank(s);
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string? Clip(string? s, int max) => s is null || s.Length <= max ? s : s[..max];

    private static IResult BadRequest(string detail) =>
        Results.Json(new { error = "bad_request", detail }, statusCode: 400);

    private static IResult DbUnavailable() =>
        Results.Json(new { error = "unavailable", detail = "Persistence is not configured." }, statusCode: 503);
}
