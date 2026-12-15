using System.Text.Json;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace ClubDoorman.Test;

public sealed partial class MessageProcessorMlOverrideTests
{
    [TestCase(false, null, false, true)]
    [TestCase(false, null, true, false)]
    [TestCase(true, null, false, false)]
    [TestCase(true, "", false, false)]
    [TestCase(true, "-1001234567890", false, true)]
    [TestCase(true, "-1009876543210, -1001234567890", false, true)]
    [TestCase(true, "-1009876543210", false, false)]
    [TestCase(true, "-1001234567890", true, false)]
    public async Task JoinUpdate_RespectsDiscussionCaptchaSettings(
        bool isDiscussionChat,
        string? enabledChats,
        bool captchaDisabled,
        bool expectedCaptcha
    )
    {
        await using var fixture = await Fixture.CreateForJoinCaptcha(
            enabledChats,
            disabledChats: captchaDisabled ? PaidChat.ToString() : null,
            linkedChatId: isDiscussionChat ? -1002222222222 : null
        );

        await fixture.Join(PaidChat);

        var messages = fixture.Requests.Where(x => x.Method == "sendMessage").ToArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(messages, Has.Length.EqualTo(expectedCaptcha ? 1 : 0));
            Assert.That(fixture.IsCaptchaNeeded(PaidChat), Is.EqualTo(expectedCaptcha));
        }
        if (!expectedCaptcha)
            return;

        using var request = JsonDocument.Parse(messages.Single().Body);
        var body = request.RootElement;
        var text = body.GetProperty("text").GetString()!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(body.GetProperty("chat_id").GetInt64(), Is.EqualTo(PaidChat));
            Assert.That(body.GetProperty("ephemeral_message_parameters").GetProperty("receiver_user_id").GetInt64(), Is.EqualTo(42));
            Assert.That(text, Does.Contain("Антиспам"));
        }

        var correctAnswer = Captcha.CaptchaList.FindIndex(x => text.Contains(x.Description, StringComparison.Ordinal));
        var callbackData = body.GetProperty("reply_markup")
            .GetProperty("inline_keyboard")
            .EnumerateArray()
            .SelectMany(row => row.EnumerateArray())
            .Select(button => button.GetProperty("callback_data").GetString()!)
            .Single(data => CaptchaManager.ParseCaptchaCallback(data)?.Chosen == correctAnswer);
        await fixture.AnswerCaptcha(PaidChat, callbackData);

        Assert.That(fixture.IsCaptchaNeeded(PaidChat), Is.False);
    }

    [Test]
    public async Task JoinUpdate_ApprovedUserSkipsCaptchaEvenWhenEnabledForDiscussionChat()
    {
        await using var fixture = await Fixture.CreateForJoinCaptcha(
            enabledChats: PaidChat.ToString(),
            disabledChats: null,
            linkedChatId: -1002222222222
        );

        await fixture.Join(PaidChat, approved: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fixture.Requests.Where(x => x.Method == "sendMessage"), Is.Empty);
            Assert.That(fixture.IsCaptchaNeeded(PaidChat), Is.False);
        }
    }

    private sealed partial class Fixture
    {
        public static Task<Fixture> CreateForJoinCaptcha(string? enabledChats, string? disabledChats, long? linkedChatId) =>
            Create(
                score: -1f,
                llmProbability: 0.0,
                llmAvailable: false,
                environmentOverrides: new Dictionary<string, string?>
                {
                    ["DOORMAN_CAPTCHA_DISCUSSION_ENABLE"] = enabledChats,
                    ["DOORMAN_CAPTCHA_DISABLE"] = disabledChats,
                    ["DOORMAN_WELCOME_CHAT_ID"] = null,
                },
                telegramResponseOverride: method =>
                    method == "getChat" && linkedChatId is { } channelId
                        ? JsonResponse(
                            new
                            {
                                ok = true,
                                result = new
                                {
                                    id = PaidChat,
                                    type = "supergroup",
                                    title = "Joined chat",
                                    linked_chat_id = channelId,
                                },
                            }
                        )
                        : null
            );

        public bool IsCaptchaNeeded(long chatId) => _services.GetRequiredService<CaptchaManager>().IsCaptchaNeeded(chatId, _user);

        public async Task Join(long chatId, bool approved = false)
        {
            await _services.GetRequiredService<HybridCache>().SetAsync($"user:banned:{_user.Id}", false);
            if (approved)
                await _services.GetRequiredService<UserManager>().Approve(_user.Id);

            using var stopping = new CancellationTokenSource();
            try
            {
                await _services
                    .GetRequiredService<MessageProcessor>()
                    .HandleUpdate(
                        new Update
                        {
                            ChatMember = new ChatMemberUpdated
                            {
                                Chat = new Chat
                                {
                                    Id = chatId,
                                    Type = ChatType.Supergroup,
                                    Title = "Joined chat",
                                },
                                From = _user,
                                Date = DateTime.UtcNow,
                                OldChatMember = new ChatMemberLeft { User = _user },
                                NewChatMember = new ChatMemberMember { User = _user },
                            },
                        },
                        stopping.Token
                    );
            }
            finally
            {
                await stopping.CancelAsync();
            }
        }

        public Task AnswerCaptcha(long chatId, string callbackData) =>
            _services
                .GetRequiredService<MessageProcessor>()
                .HandleUpdate(
                    new Update
                    {
                        CallbackQuery = new CallbackQuery
                        {
                            Id = "captcha-answer",
                            From = _user,
                            Data = callbackData,
                            Message = new Message
                            {
                                Id = 124,
                                Chat = new Chat { Id = chatId, Type = ChatType.Supergroup },
                            },
                        },
                    },
                    CancellationToken.None
                );
    }
}
