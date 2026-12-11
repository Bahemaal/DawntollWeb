using Dawntoll.Core.Multiplayer;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Dawntoll.Core.Networking;

public sealed record SessionDescription(string Type, string Sdp);

public sealed record SignalEnvelope(int V, string SessionId, string Type, string Sdp, string Version, int CallsignId);

public static class SignalCodec
{
    public static string Version { get; } = typeof(SignalCodec).Assembly.GetName().Version!.ToString(3);
    public const int Protocol = 6;
    public const int MaximumSize = 24000;

    public static string Encode(SessionDescription description, string sessionId, int callsignId = 1)
    {
        var envelope = new SignalEnvelope(Protocol, sessionId, description.Type, description.Sdp, Version, callsignId);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(envelope, WireJsonContext.Default.SignalEnvelope);
        using var output = new MemoryStream();
        using (var compression = new DeflateStream(output, CompressionLevel.SmallestSize, true))
            compression.Write(bytes);
        var token = Convert.ToBase64String(output.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"{(description.Type == "offer" ? "invite" : "answer")}={token}";
    }

    public static SignalEnvelope Decode(string input, string? expectedType = null)
    {
        var token = input.Trim();
        if (token.Length > MaximumSize) throw new ConnectionException("SIGNAL_TOO_LARGE", "Ссылка слишком длинная. Скопируйте её заново из Dawntoll.");
        if (token.Contains('#'))
        {
            if (!Uri.TryCreate(token, UriKind.Absolute, out var uri)) throw new ConnectionException("SIGNAL_URL_INVALID", "Адрес ссылки повреждён. Вставьте полную ссылку из Dawntoll.");
            token = uri.Fragment[1..];
        }
        string? prefix = null;
        foreach (var label in new[] { "invite", "answer" })
            if (token.StartsWith(label + "=", StringComparison.Ordinal))
            {
                prefix = label;
                token = token[(label.Length + 1)..];
                break;
            }
        if (token.Length == 0 || token.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_'))
            throw new ConnectionException("SIGNAL_FORMAT_INVALID", "Вставьте ссылку приглашения (#invite=) или ответа (#answer=) целиком.");
        SignalEnvelope signal;
        try
        {
            var base64 = token.Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight((base64.Length + 3) / 4 * 4, '=');
            using var stream = new MemoryStream(Convert.FromBase64String(base64));
            using var compression = new DeflateStream(stream, CompressionMode.Decompress);
            using var output = new MemoryStream();
            var buffer = new byte[2048];
            int count;
            while ((count = compression.Read(buffer)) > 0)
            {
                if (output.Length + count > MaximumSize) throw new InvalidDataException();
                output.Write(buffer, 0, count);
            }
            signal = JsonSerializer.Deserialize(output.ToArray(), WireJsonContext.Default.SignalEnvelope) ?? throw new JsonException();
        }
        catch (Exception error) when (error is FormatException or InvalidDataException or JsonException or IOException)
        {
            throw new ConnectionException("SIGNAL_CORRUPT", "Данные ссылки повреждены или обрезаны. Попросите отправить ссылку целиком.");
        }
        if (signal.V != Protocol || signal.Version != Version) throw new ConnectionException("SIGNAL_VERSION", "Версия ссылки не поддерживается. Обновите сайт у обоих участников.");
        if (!Callsign.IsValid(signal.CallsignId) || signal.Type is not ("offer" or "answer") || string.IsNullOrEmpty(signal.Sdp) || !Guid.TryParseExact(signal.SessionId, "D", out _))
            throw new ConnectionException("SIGNAL_DATA_INVALID", "В ссылке отсутствуют необходимые данные соединения. Создайте её заново.");
        if (prefix != null && (prefix == "invite" ? "offer" : "answer") != signal.Type)
            throw new ConnectionException("SIGNAL_LABEL_MISMATCH", "Метка ссылки не соответствует содержимому. Не меняйте #invite= и #answer= вручную.");
        if (expectedType != null && signal.Type != expectedType)
            throw new ConnectionException("SIGNAL_WRONG_TYPE", expectedType == "answer" ? "Это приглашение хоста. Здесь нужен ответ гостя (#answer=)." : "Это ответ гостя. Здесь нужно приглашение хоста (#invite=).");
        return signal;
    }

    public static string Link(string token, string pageAddress)
    {
        var builder = new UriBuilder(pageAddress) { Fragment = token, Query = "" };
        return builder.Uri.AbsoluteUri;
    }
}
