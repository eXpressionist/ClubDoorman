using System.Globalization;

namespace ClubDoorman;

/// <summary>
/// What the checks found in the text of one message. The user profile is deliberately not here: spam profiles post harmless
/// on-topic messages, so a clean text must never make up for a bad profile. The two are judged apart and the strictest verdict wins.
/// </summary>
internal sealed record MessageSignals
{
    public required int LookalikeWords { get; init; }
    public required bool UnwantedChars { get; init; }
    public required bool TooManyEmojis { get; init; }
    public required bool StopWords { get; init; }
    public required bool OnlyHello { get; init; }
    public required bool Duplicate { get; init; }
    public required bool EmDash { get; init; }

    /// <summary>Filled in last: the classifier may still be training when the simple filters have already decided.</summary>
    public float MlScore { get; set; }

    /// <summary>Null when the LLM was not asked or did not answer, which is not the same as a confident "not spam".</summary>
    public double? LlmProbability { get; set; }
}

/// <summary>Penalty points for the text of one message.</summary>
internal sealed record MessageScore(int Points, string Breakdown)
{
    public static MessageScore From(MessageSignals signals)
    {
        // each of these deletes or bans on its own, so a clean ML or LLM verdict gives no discount on them
        (string Name, int Points)[] rules =
        [
            ("подмена букв", signals.LookalikeWords > 2 ? 10 : 0),
            ("необычные буквы", signals.UnwantedChars ? 7 : 0),
            ("много эмоджи", signals.TooManyEmojis ? 7 : 0),
            ("стоп-слова", signals.StopWords ? 7 : 0),
            // an Arabic greeting is one offence, not two
            ("только привет", signals.OnlyHello && !signals.UnwantedChars ? 7 : 0),
        ];
        (string Name, int Points)[] hints =
        [
            ("ML", MlPoints(signals.MlScore)),
            ("LLM", signals.LlmProbability is { } probability ? LlmPoints(probability) : 0),
            ("подмена букв", signals.LookalikeWords is 1 or 2 ? 2 : 0),
            ("дубль", signals.Duplicate ? 3 : 0),
            ("тире", signals.EmDash ? 1 : 0),
        ];

        var points = rules.Sum(x => x.Points) + Math.Max(0, hints.Sum(x => x.Points));
        var breakdown = rules
            .Concat(hints)
            .Where(x => x.Points != 0)
            .Select(x => $"{x.Name} {x.Points.ToString("+0;-0", CultureInfo.InvariantCulture)}");
        return new MessageScore(points, string.Join(", ", breakdown));
    }

    // the score is a logit, and ham sits far below zero: about 97% of it scores under -0.5
    private static int MlPoints(float score) =>
        score switch
        {
            <= -1f => -1,
            <= -0.5f => 0,
            <= 0f => 2,
            <= Consts.ClassifierSpamScoreThreshold => 3,
            <= 1f => 4,
            <= 2f => 5,
            <= 3f => 6,
            _ => 10,
        };

    private static int LlmPoints(double probability) =>
        probability switch
        {
            <= 0.1 => -1,
            <= 0.3 => 0,
            < 0.6 => 1,
            < Consts.LlmLowProbability => 3,
            < Consts.LlmHighProbability => 5,
            < 0.97 => 7,
            _ => 8,
        };
}

/// <summary>Points that trigger each action; null means the chat never gets that action for a message text.</summary>
internal sealed record ScoreThresholds(int? Report, int Delete, int? Ban)
{
    public static readonly ScoreThresholds Paid = new(4, 7, 10);

    // nobody reads reports from a free chat
    public static readonly ScoreThresholds Free = new(null, 4, 10);

    // honest marketing talk looks like spam
    public static readonly ScoreThresholds Marketologs = new(4, 7, null);

    public CheckResult Judge(int points) =>
        points >= Ban ? CheckResult.Banned
        : points >= Delete ? CheckResult.Deleted
        : points >= Report ? CheckResult.Suspicious
        : CheckResult.Pass;
}
