using System.Globalization;
using System.Text;

namespace Corathing.Widgets.Basics.DataSources.Links;

// Windows/WPF 에 의존하지 않는다 (테스트 프로젝트가 이 파일을 링크해서 검증).

public enum LinkPayloadFormat
{
    Text,
    Hex,
}

/// <summary>
/// 상태 파일에는 숫자로 저장되므로 값을 끼워 넣지 말고 끝에만 추가한다.
/// </summary>
public enum LinkLineEnding
{
    None,
    Lf,
    CrLf,
    Cr,
}

public static class LinkPayload
{
    /// <summary>
    /// 보낼 바이트로 바꾼다. Hex 는 공백·쉼표·<c>0x</c>·<c>-</c>·<c>:</c> 를 무시하고 두 글자씩 읽는다. 줄 끝은 Text 에만 붙인다.
    /// </summary>
    /// <exception cref="FormatException">16진수가 아니거나 글자 수가 홀수.</exception>
    public static byte[] Encode(string text, LinkPayloadFormat format, LinkLineEnding lineEnding)
    {
        if (format == LinkPayloadFormat.Hex)
            return ParseHex(text);
        return Encoding.UTF8.GetBytes(text + LineEndingText(lineEnding));
    }

    public static string Decode(ReadOnlySpan<byte> bytes, LinkPayloadFormat format)
    {
        if (format == LinkPayloadFormat.Text)
            return Encoding.UTF8.GetString(bytes);
        var hex = Convert.ToHexString(bytes);
        var builder = new StringBuilder(hex.Length * 3 / 2);
        for (var i = 0; i < hex.Length; i += 2)
        {
            if (i > 0)
                builder.Append(' ');
            builder.Append(hex, i, 2);
        }
        return builder.ToString();
    }

    public static string LineEndingText(LinkLineEnding lineEnding) => lineEnding switch
    {
        LinkLineEnding.Lf => "\n",
        LinkLineEnding.CrLf => "\r\n",
        LinkLineEnding.Cr => "\r",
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
/// 바이트 스트림을 메시지로 나눈다. Lf/CrLf 는 <c>\n</c> 에서 나누고 끝의 <c>\r</c> 를 떼며,
/// Cr 은 <c>\r</c> 에서 나누고 앞의 <c>\n</c> 을 뗀다. None 이면 받은 덩어리 그대로.
/// 줄 끝 없이 너무 길어지면 그만큼을 한 메시지로 내보낸다.
/// </summary>
public sealed class LinkFramer
{
    public const int MaximumMessageLength = 64 * 1024;

    private readonly LinkLineEnding _lineEnding;
    private readonly List<byte> _buffer = new();

    public LinkFramer(LinkLineEnding lineEnding)
    {
        _lineEnding = lineEnding;
    }

    public IReadOnlyList<byte[]> Push(ReadOnlySpan<byte> chunk)
    {
        if (_lineEnding == LinkLineEnding.None)
            return chunk.IsEmpty ? [] : [chunk.ToArray()];

        var delimiter = _lineEnding == LinkLineEnding.Cr ? (byte)'\r' : (byte)'\n';
        var messages = new List<byte[]>();
        foreach (var b in chunk)
        {
            if (b == delimiter)
            {
                var length = _lineEnding != LinkLineEnding.Cr && _buffer.Count > 0 && _buffer[^1] == (byte)'\r'
                    ? _buffer.Count - 1 : _buffer.Count;
                messages.Add(_buffer.GetRange(0, length).ToArray());
                _buffer.Clear();
                continue;
            }
            if (_lineEnding == LinkLineEnding.Cr && b == (byte)'\n' && _buffer.Count == 0)
                continue;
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

public static class LinkValues
{
    /// <summary>
    /// 참거짓 글자. true/on/1/yes, false/off/0/no (대소문자 무시).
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

    public static bool TryParseNumber(string? text, out double value)
        => double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    public static string FormatNumber(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}
