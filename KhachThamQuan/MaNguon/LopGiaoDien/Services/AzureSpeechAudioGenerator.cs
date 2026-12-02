using System.Text;
using System.Text.RegularExpressions;

namespace VisitorGuide.Api.Services;

public sealed class AzureSpeechAudioGenerator(HttpClient httpClient, IConfiguration configuration)
{
    private static readonly IReadOnlyDictionary<string, string> VoiceNames =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["vi"] = "vi-VN-HoaiMyNeural",
            ["en"] = "en-US-JennyNeural",
            ["fr"] = "fr-FR-DeniseNeural",
            ["ja"] = "ja-JP-NanamiNeural",
            ["jp"] = "ja-JP-NanamiNeural",
            ["ko"] = "ko-KR-SunHiNeural",
            ["kr"] = "ko-KR-SunHiNeural",
            ["zh"] = "zh-CN-XiaoxiaoNeural",
            ["cn"] = "zh-CN-XiaoxiaoNeural"
        };

    public static string GetVoiceName(string languageCode) =>
        VoiceNames.TryGetValue(languageCode, out var voiceName)
            ? voiceName
            : throw new NotSupportedException(
                $"Azure Speech chưa được cấu hình giọng đọc cho ngôn ngữ '{languageCode}'.");

    public async Task<byte[]> GenerateMp3Async(
        string text,
        string languageCode,
        string voiceLocale,
        double speechRate,
        double pitch,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new ArgumentException("Nội dung thuyết minh không được để trống.", nameof(text));
        }

        var voiceName = GetVoiceName(languageCode);

        var key = configuration["Speech:Azure:Key"];
        var region = configuration["Speech:Azure:Region"];
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(region))
        {
            throw new InvalidOperationException(
                "Chưa cấu hình Azure Speech. Hãy đặt Speech__Azure__Key và Speech__Azure__Region.");
        }

        if (!Regex.IsMatch(region, "^[a-z0-9]+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            throw new InvalidOperationException("Azure Speech Region không hợp lệ.");
        }

        var locale = string.IsNullOrWhiteSpace(voiceLocale) ? voiceName[..5] : voiceLocale;
        if (!Regex.IsMatch(locale, "^[a-zA-Z]{2,3}(-[a-zA-Z0-9]{2,8})*$", RegexOptions.CultureInvariant))
        {
            throw new ArgumentException("Mã vùng giọng đọc không hợp lệ.", nameof(voiceLocale));
        }

        var ratePercent = Math.Clamp(speechRate, 0.5, 2.0) * 100;
        var pitchSemitones = 12 * Math.Log2(Math.Clamp(pitch, 0.5, 2.0));
        var pitchValue = $"{pitchSemitones:+0.##;-0.##;0}st";
        var safeText = System.Security.SecurityElement.Escape(text);
        var safeLocale = System.Security.SecurityElement.Escape(locale);
        var ssml = $"""
            <speak version="1.0" xmlns="http://www.w3.org/2001/10/synthesis" xml:lang="{safeLocale}">
              <voice name="{voiceName}">
                <prosody rate="{ratePercent:0}%" pitch="{pitchValue}">{safeText}</prosody>
              </voice>
            </speak>
            """;

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"https://{region}.tts.speech.microsoft.com/cognitiveservices/v1");
        request.Headers.Add("Ocp-Apim-Subscription-Key", key);
        request.Headers.TryAddWithoutValidation("X-Microsoft-OutputFormat", "audio-24khz-48kbitrate-mono-mp3");
        request.Content = new StringContent(ssml, Encoding.UTF8, "application/ssml+xml");

        using var response = await httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var detail = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                $"Azure Speech returned {(int)response.StatusCode}: {detail}",
                null,
                response.StatusCode);
        }

        var audio = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        var hasId3Header = audio.AsSpan().StartsWith("ID3"u8);
        var hasMpegFrameHeader = audio.Length >= 2
            && audio[0] == 0xFF
            && (audio[1] & 0xE0) == 0xE0;
        if (!hasId3Header && !hasMpegFrameHeader)
        {
            throw new InvalidDataException("Azure Speech returned an empty or invalid MP3 response.");
        }

        return audio;
    }
}
