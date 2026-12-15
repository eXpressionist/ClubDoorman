using System.Collections.Frozen;

namespace ClubDoorman;

internal partial class Config
{
    public FrozenSet<long> CaptchaDiscussionEnabledChats { get; private set; } = FrozenSet<long>.Empty;
    public FrozenSet<long> IgnoreReportChannels { get; private set; } = FrozenSet<long>.Empty;
    public long? WelcomeChatId { get; } =
        long.TryParse(Environment.GetEnvironmentVariable("DOORMAN_WELCOME_CHAT_ID"), out var chatId) ? chatId : null;

    private void LoadSideSettings()
    {
        CaptchaDiscussionEnabledChats = GetChatsFromEnv("DOORMAN_CAPTCHA_DISCUSSION_ENABLE");
        IgnoreReportChannels = GetChatsFromEnv("DOORMAN_CHANNELS_IGNORE_REPORT");
    }
}
