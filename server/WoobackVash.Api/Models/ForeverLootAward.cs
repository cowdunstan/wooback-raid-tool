namespace WoobackVash.Api.Models;

/// <summary>
/// One item the guild handed out on WoW: Forever: the Forever twin of <see cref="LootAward"/>,
/// kept in its own table so Forever loot never reaches the TBC loot log, history or stats.
///
/// Winners and bidders are recorded by the name the loot master's export (or the officer
/// typing it) gave, and resolved to a Forever roster <c>name-surname</c> slug when the name
/// pins one down. The slug is not a foreign key: a <see cref="ForeverCharacter"/> row exists only
/// once a character is claimed or assigned, and loot shouldn't wait for that. A name the roster
/// can't place keeps a null slug and still shows by name; a later import retries it.
/// </summary>
public class ForeverLootAward
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public required string ItemName { get; set; }
    public long? ItemId { get; set; }
    public string? Note { get; set; }

    /// <summary>The winner as given, e.g. Gargul's <c>awardedTo</c>. Null for a disenchant.</summary>
    public string? WinnerName { get; set; }

    /// <summary>The winner's Forever roster slug, when <see cref="WinnerName"/> resolved to one.</summary>
    public string? WinnerSlug { get; set; }

    /// <summary>The winner's class as the rest of the app spells it (<c>warrior</c>, …), from the
    /// export or the roster.</summary>
    public string? WinnerClass { get; set; }

    /// <summary>True when the item was disenchanted (Gargul <c>awardedTo == "|de|"</c>).</summary>
    public bool Disenchanted { get; set; }

    /// <summary>Master looter who handed the item out, as the export names them.</summary>
    public string? AwardedBy { get; set; }

    /// <summary>Discord id of the officer who imported or typed the award.</summary>
    public string? EnteredByUid { get; set; }

    /// <summary>Gargul's stable per-award id. Unique — makes re-import idempotent.</summary>
    public string? Checksum { get; set; }

    // Gargul's award flags, kept for fidelity.
    public bool OffSpec { get; set; }
    public bool SoftReserve { get; set; }
    public bool Tmb { get; set; }
    public bool Wishlist { get; set; }
    public bool PlusOne { get; set; }

    public List<ForeverLootRoll> Rolls { get; set; } = new();

    public DateTimeOffset AwardedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>One bid on a <see cref="ForeverLootAward"/> — a row of Gargul's <c>Rolls</c>.</summary>
public class ForeverLootRoll
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid AwardId { get; set; }
    public ForeverLootAward? Award { get; set; }

    /// <summary>The bidder as the export names them.</summary>
    public required string PlayerName { get; set; }

    /// <summary>The bidder's Forever roster slug, when the name resolved to one.</summary>
    public string? PlayerSlug { get; set; }

    public string? Class { get; set; }
    public int Amount { get; set; }

    /// <summary>Gargul roll classification, e.g. "MS" or "OS".</summary>
    public string? Classification { get; set; }
    public int? Priority { get; set; }
    public int? PlusOneState { get; set; }

    public DateTimeOffset RolledAt { get; set; }
}
