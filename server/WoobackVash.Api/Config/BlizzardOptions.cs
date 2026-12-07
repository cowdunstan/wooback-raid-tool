namespace WoobackVash.Api.Config;

/// <summary>
/// Blizzard Game Data API config, used for the guild-roster sync. Credentials are
/// secrets (env / user-secrets); the guild identity mirrors the Warcraft Logs one —
/// wooback on Dreamscythe (US). Dreamscythe is a Classic Anniversary realm, which has
/// its own namespace (…-classicann-…): neither retail's (profile-us) nor Classic Era's
/// (profile-classic1x-us) can see the realm at all — they 404 on the guild.
/// </summary>
public class BlizzardOptions
{
    public const string SectionName = "Blizzard";

    public string OAuthUrl { get; set; } = "https://oauth.battle.net/token";
    public string ApiHost { get; set; } = "https://us.api.blizzard.com";
    public string Namespace { get; set; } = "profile-classicann-us";

    /// <summary>Namespace for game data rather than a character/guild profile — item
    /// names and ids. Same expansion, "static" instead of "profile": on classicann this
    /// is TBC (2.5.x), which is what makes an item search return Black Temple loot and
    /// not the retail item that reused the name.</summary>
    public string StaticNamespace { get; set; } = "static-classicann-us";

    public string Locale { get; set; } = "en_US";

    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";

    /// <summary>Realm and guild slugs as they appear in Blizzard API paths (lowercase,
    /// dash-separated).</summary>
    public string RealmSlug { get; set; } = "dreamscythe";
    public string GuildSlug { get; set; } = "wooback";

    /// <summary>Display name stored on characters found on the roster.</summary>
    public string GuildName { get; set; } = "wooback";

    /// <summary>How long a fetched roster stays fresh (seconds). The roster changes a
    /// handful of times a week; officers can force a refresh past this. Default 15 min.</summary>
    public int CacheTtlSeconds { get; set; } = 900;

    /// <summary>Per-request timeout (seconds) so a stalled upstream can't hang the sync.</summary>
    public int RequestTimeoutSeconds { get; set; } = 12;

    public string RosterUrl =>
        $"{ApiHost.TrimEnd('/')}/data/wow/guild/{RealmSlug}/{GuildSlug}/roster" +
        $"?namespace={Namespace}&locale={Locale}";

    /// <summary>WoW: Forever, which shares the credentials, host and locale above but
    /// nothing else. See <see cref="BlizzardForeverOptions"/>.</summary>
    public BlizzardForeverOptions Forever { get; set; } = new();
}

/// <summary>
/// The WoW: Forever namespaces (<c>Blizzard:Forever</c>). Blizzard hasn't documented
/// them; the community found them by probing, and they answer to our client-credentials
/// token like any other. Forever is <b>realmless</b>: there is no realm index, a guild is
/// addressed by its slug alone (<c>/data/wow/guild/{slug}</c>), and a character by
/// name and surname (<c>/profile/wow/character/{name}-{surname}</c>, lowercase). Profiles
/// carry <c>surname</c> and <c>ruleset</c> where Classic carries <c>realm</c>.
/// </summary>
public class BlizzardForeverOptions
{
    /// <summary>Characters and guilds. Note the guild routes sit under <c>/data/</c>
    /// but still take the <i>profile</i> namespace, as on every other flavour.</summary>
    public string Namespace { get; set; } = "profile-forever-us";

    /// <summary>Game data: items, classes, races. Blizzard versions it behind the
    /// scenes (links come back as <c>static-1.60.1_…-forever-us</c>); ask for the short
    /// name, which follows the current build.</summary>
    public string StaticNamespace { get; set; } = "static-forever-us";

    public string GuildSlug { get; set; } = "wooback";

    public string GuildRosterUrl(string apiHost, string locale) =>
        $"{apiHost.TrimEnd('/')}/data/wow/guild/{GuildSlug}/roster?namespace={Namespace}&locale={locale}";
}
