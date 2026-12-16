using System.Globalization;
using System.Text;

namespace Corathing.Widgets.Basics.DataSources.Sockets;

// Windows/WPF 에 의존하지 않는다 (테스트 프로젝트가 이 파일을 링크해서 검증).

public enum SocketProtocol
{
    Tcp,
    Udp,
}

public enum SocketPayloadFormat
{
    Text,
    Hex,
}

public enum SocketLineEnding
{
    None,
    Lf,
    CrLf,
}

public static class SocketPayload
{
    /// <summary>
    /// 보낼 바이트로 바꾼다. Hex 는 공백·쉼표·<c>0x</c>·<c>-</c> 를 무시하고 두 글자씩 읽는다. 줄 끝은 Text 에만 붙인다.
    /// </summary>
    /// <exception cref="FormatException">16진수가 아니거나 글자 수가 홀수.</exception>
    public static byte[] Encode(string text, SocketPayloadFormat format, SocketLineEnding lineEnding)
    {
        if (format == SocketPayloadFormat.Hex)
            return ParseHex(text);
        return Encoding.UTF8.GetBytes(text + LineEndingText(lineEnding));
    }

    public static string Decode(ReadOnlySpan<byte> bytes, SocketPayloadFormat format)
        => format == SocketPayloadFormat.Hex
            ? Convert.ToHexString(bytes).Chunk(2).Aggregate(new StringBuilder(), (sb, pair) =>
                (sb.Length > 0 ? sb.Append(' ') : sb).Append(pair)).ToString()
            : Encoding.UTF8.GetString(bytes);

    public static string LineEndingText(SocketLineEnding lineEnding) => lineEnding switch
    {
        SocketLineEnding.Lf => "\n",
        SocketLineEnding.CrLf => "\r\n",
        _ => "",
    };

    private static byte[] ParseHex(string text)
    {
        var digits = new StringBuilder();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '0' && i + 1 < text.Length && (text[i + 1] == 'x' || text[i + 1] == 'X'))
            {
                i += 2;
                continue;
            }
            if (char.IsWhiteSpace(c) || c is ',' or '-' or ':')
            {
                i++;
                continue;
            }
            if (!Uri.IsHexDigit(c))
                throw new FormatException($"'{c}' is not a hex digit");
            digits.Append(c);
            i++;
        }
        if (digits.Length % 2 != 0)
            throw new FormatException("hex needs two digits per byte");
        return Convert.FromHexString(digits.ToString());
    }
}

/// <summary>
/// TCP 스트림을 메시지로 나눈다. 줄 끝이 있으면 줄 단위(끝의 <c>\r</c> 는 뗌), 없으면 받은 덩어리 그대로.
/// 줄 끝 없이 너무 길어지면 그만큼을 한 메시지로 내보낸다.
/// </summary>
public sealed class SocketFramer
{
    public const int MaximumMessageLength = 64 * 1024;

    private readonly SocketLineEnding _lineEnding;
    private readonly List<byte> _buffer = new();

    public SocketFramer(SocketLineEnding lineEnding)
    {
        _lineEnding = lineEnding;
    }

    public IReadOnlyList<byte[]> Push(ReadOnlySpan<byte> chunk)
    {
        if (_lineEnding == SocketLineEnding.None)
            return chunk.IsEmpty ? [] : [chunk.ToArray()];

        var messages = new List<byte[]>();
        foreach (var b in chunk)
        {
            if (b == (byte)'\n')
            {
                var length = _buffer.Count > 0 && _buffer[^1] == (byte)'\r' ? _buffer.Count - 1 : _buffer.Count;
                messages.Add(_buffer.GetRange(0, length).ToArray());
                _buffer.Clear();
                continue;
            }
            _buffer.Add(b);
            if (_buffer.Count >= MaximumMessageLength)
            {
                messages.Add(_buffer.ToArray());
                _buffer.Clear();
            }
        }
        return messages;
    }

    public void Reset() => _buffer.Clear();
}

public static class SocketValues
{
    /// <summary>
    /// <c>set connected</c> 의 값. true/on/1/yes, false/off/0/no.
    /// </summary>
    public static bool TryParseBoolean(string? text, out bool value)
    {
        switch (text?.Trim().ToLowerInvariant())
        {
            case "true" or "on" or "1" or "yes":
                value = true;
                return true;
            case "false" or "off" or "0" or "no":
                value = false;
                return true;
            default:
                value = false;
                return false;
        }
    }

    public static string Describe(SocketProtocol protocol, string? host, int port)
        => $"{protocol.ToString().ToLowerInvariant()}://{host}:{port.ToString(CultureInfo.InvariantCulture)}";
}
