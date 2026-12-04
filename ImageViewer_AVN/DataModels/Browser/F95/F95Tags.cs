namespace ImageViewer_AVN.DataModels.Browser.F95;

/// <summary>
/// Static id → name tables for F95zone's latest_alpha/latest_data.php ("Latest Updates") endpoint,
/// which only returns numeric ids. Names were resolved by matching each thread's tag ids against the
/// tag names on its public thread page (108 of 115 game tags; the rest never
/// appear on guest-visible pages and are left out).
/// </summary>
public static class F95Tags
{
    /// <summary>Thread tags (filter with <c>tags[]=</c>; every tag must match).</summary>
    public static readonly IReadOnlyDictionary<int, string> TagNamesById = new Dictionary<int, string>
    {
        [30] = "incest", [44] = "slave", [45] = "rpg",
        [75] = "milf", [103] = "corruption", [105] = "bestiality",
        [107] = "3dcg", [111] = "mind control", [130] = "big tits",
        [141] = "sci-fi", [162] = "adventure", [173] = "male protagonist",
        [174] = "male domination", [176] = "masturbation", [179] = "fantasy",
        [181] = "lesbian", [182] = "monster", [191] = "futa/trans",
        [199] = "trainer", [215] = "tentacles", [216] = "bukkake",
        [225] = "pregnancy", [237] = "oral sex", [254] = "harem",
        [258] = "netorare", [259] = "handjob", [264] = "bdsm",
        [278] = "creampie", [290] = "lactation", [322] = "multiple endings",
        [327] = "twins", [330] = "romance", [339] = "blackmail",
        [348] = "dating sim", [351] = "teasing", [354] = "superpowers",
        [360] = "gay", [361] = "humor", [362] = "trap",
        [374] = "prostitution", [382] = "furry", [384] = "exhibitionism",
        [392] = "female protagonist", [394] = "monster girl", [408] = "paranormal",
        [411] = "titfuck", [448] = "simulator", [449] = "management",
        [452] = "turn based combat", [480] = "stripping", [485] = "voyeurism",
        [498] = "group sex", [505] = "parody", [522] = "text based",
        [535] = "groping", [547] = "school setting", [550] = "combat",
        [553] = "footjob", [606] = "cosplay", [628] = "strategy",
        [670] = "sexual harassment", [689] = "scat", [708] = "horror",
        [728] = "graphic violence", [736] = "japanese game", [749] = "shota",
        [757] = "vore", [769] = "spanking", [783] = "animated",
        [817] = "big ass", [833] = "virgin", [871] = "humiliation",
        [875] = "transformation", [894] = "interracial", [895] = "virtual reality",
        [916] = "ahegao", [924] = "cheating", [1111] = "kinetic novel",
        [1254] = "urination", [1305] = "sleep sex", [1407] = "dilf",
        [1434] = "3d game", [1471] = "puzzle", [1476] = "possession",
        [1483] = "internal view", [1506] = "voiced", [1507] = "2dcg",
        [1525] = "point & click", [1556] = "multiple penetration", [1766] = "pov",
        [1828] = "necrophilia", [2209] = "vaginal sex", [2214] = "2d game",
        [2215] = "sissification", [2216] = "sex toys", [2217] = "drugs",
        [2218] = "religion", [2229] = "mobile game", [2234] = "swinging",
        [2241] = "anal sex", [2242] = "multiple protagonist", [2246] = "character creation",
        [2247] = "censored", [2249] = "dystopian setting", [2252] = "female domination",
        [2255] = "futa/trans protagonist", [2257] = "sandbox", [2265] = "ai cg",
    };

    /// <summary>Engine prefixes (filter with <c>prefixes[]=</c>; any engine may match).</summary>
    public static readonly IReadOnlyDictionary<int, string> EngineNamesById = new Dictionary<int, string>
    {
        [2] = "RPGM", [3] = "Unity", [4] = "HTML", [6] = "Java",
        [7] = "Ren'Py", [8] = "Flash", [13] = "VN", [14] = "Others",
        [30] = "Wolf RPG", [31] = "Unreal Engine", [116] = "Godot",
    };

    /// <summary>Development-status prefixes (filter with <c>prefixes[]=</c>; any status may match).</summary>
    public static readonly IReadOnlyDictionary<int, string> StatusNamesById = new Dictionary<int, string>
    {
        [18] = "Completed", [20] = "Onhold", [22] = "Abandoned",
    };
}
