using Anthropic;
using Anthropic.Models.Beta.Messages;

namespace MyTube;

/// <summary>Claude API로 텍스트를 한국어로 번역한다.</summary>
internal static class ClaudeTranslator
{
    private const string Model = "claude-opus-5-5";

    private const string SystemPrompt =
        "You are a translator. Translate the text the user sends into natural, fluent Korean. " +
        "Reply with the translation only: no explanations, notes, quotes or headings. " +
        "Keep the original line breaks, list markers, URLs, code, numbers and proper nouns as they are " +
        "(write proper nouns in Korean only where a common Korean form exists). " +
        "If the text is already Korean, return it unchanged.";

    private static AnthropicClient? s_client;
    private static string? s_clientKey;

    private static AnthropicClient GetClient(string apiKey)
    {
        // 키가 바뀌었을 때만 새로 만든다(HTTP 연결 재사용).
        if (s_client is null || s_clientKey != apiKey)
        {
            s_client = new AnthropicClient { ApiKey = apiKey };
            s_clientKey = apiKey;
        }

        return s_client;
    }

    /// <summary>
    /// <paramref name="text"/>를 한국어로 번역해 반환한다.
    /// </summary>
    /// <exception cref="InvalidOperationException">API 키가 없거나, 번역이 거절된 경우.</exception>
    public static async Task<string> TranslateToKoreanAsync(string text, CancellationToken cancellationToken = default)
    {
        string apiKey = ClaudeConfig.LoadApiKey()
            ?? throw new InvalidOperationException("Claude API 키가 설정되지 않았습니다.\n도구 > 설정 > Claude 연동에서 키를 입력하세요.");

        BetaMessage response = await GetClient(apiKey).Beta.Messages.Create(new MessageCreateParams
        {
            Model = Model,
            MaxTokens = 16000,
            // 단순 번역이므로 사고량을 낮춰 빠르게 응답받는다.
            OutputConfig = new BetaOutputConfig { Effort = Effort.Low },
            // 안전 분류기가 거절하면 권장 대체 모델이 같은 호출 안에서 다시 처리한다.
            Betas = ["server-side-fallback-2026-07-01"],
            Fallbacks = new Default(),
            System = SystemPrompt,
            Messages = [new BetaUserMessageParam { Content = text }],
        }, cancellationToken);

        if (response.StopReason == "refusal")
        {
            throw new InvalidOperationException("Claude가 이 텍스트의 번역을 거절했습니다.");
        }

        string result = string.Concat(response.Content
            .Select(b => b.TryPickText(out BetaTextBlock? t) ? t.Text : null)
            .Where(t => t is not null));

        if (string.IsNullOrWhiteSpace(result))
        {
            throw new InvalidOperationException("번역 결과가 비어 있습니다.");
        }

        return result.Trim();
    }
}
