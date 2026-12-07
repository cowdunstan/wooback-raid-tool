namespace WoobackVash.Api.Models;

/// <summary>
/// What the guild knows about a WoW: Forever character beyond what Blizzard's roster says:
/// who it belongs to, and which raid team it is on. Kept apart from <see cref="Character"/>,
/// which is the TBC roster that attendance, loot and the rest of <c>legacy/</c> key on, so a
/// Forever character never turns up in a TBC report.
///
/// Level, class and rank are deliberately <i>not</i> stored: they come live from the Blizzard
/// roster (<c>BlizzardService.GetForeverGuildRosterAsync</c>), joined on <see cref="Slug"/>.
/// A row exists only once someone has claimed, linked or assigned the character.
/// </summary>
public class ForeverCharacter
{
    /// <summary>Blizzard's key for the character, <c>name-surname</c> in lowercase. The
    /// primary key: a Forever name-surname is unique, there being no realms.</summary>
    public required string Slug { get; set; }

    /// <summary>Name and surname as Blizzard spells them, kept so a character that has
    /// left the guild roster still shows by name on the officer page.</summary>
    public string Name { get; set; } = "";
    public string Surname { get; set; } = "";

    /// <summary>The Discord user id of the member it belongs to: claimed by them from the
    /// roster page, or linked by an officer. Null means unclaimed. A Discord id rather than
    /// a <see cref="Member"/> key, so it lines up with <see cref="LaunchPollResponse.Uid"/>
    /// for the poll answers the officer page shows beside it.</summary>
    public string? OwnerUid { get; set; }
    public DateTimeOffset? ClaimedAt { get; set; }

    /// <summary>Officer-set: <c>iron</c>, <c>iron-bench</c>, <c>storm</c>, <c>storm-bench</c>,
    /// or null for unassigned. Iron is the sweaty parsing group, Storm the semi-hardcore one.
    /// Officers only, for now: no member-facing route returns it.</summary>
    public string? Team { get; set; }

    /// <summary>Officer-set raid role for the team: <c>tank</c>, <c>healer</c> or <c>dps</c>.</summary>
    public string? Role { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
