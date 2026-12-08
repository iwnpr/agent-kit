using System.Text;

namespace CreditInfo.AgentKit.SolutionItems;

internal sealed class SolutionText
{
    private SolutionText(byte[] original, string text, Encoding encoding, byte[] preamble)
    {
        Original = original;
        Text = text;
        Encoding = encoding;
        Preamble = preamble;
        NewLine = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
    }

    public byte[] Original { get; }
    public string Text { get; }
    public Encoding Encoding { get; }
    public byte[] Preamble { get; }
    public string NewLine { get; }

    public static SolutionText Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        Encoding encoding;
        var preambleLength = 0;

        if (bytes.Length >= 4 && bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0x00 && bytes[3] == 0x00)
        {
            encoding = new UTF32Encoding(false, false, true);
            preambleLength = 4;
        }
        else if (bytes.Length >= 4 && bytes[0] == 0x00 && bytes[1] == 0x00 && bytes[2] == 0xFE && bytes[3] == 0xFF)
        {
            encoding = new UTF32Encoding(true, false, true);
            preambleLength = 4;
        }
        else if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            encoding = new UTF8Encoding(false, true);
            preambleLength = 3;
        }
        else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            encoding = new UnicodeEncoding(false, false, true);
            preambleLength = 2;
        }
        else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            encoding = new UnicodeEncoding(true, false, true);
            preambleLength = 2;
        }
        else
        {
            encoding = new UTF8Encoding(false, true);
        }

        try
        {
            var text = encoding.GetString(bytes, preambleLength, bytes.Length - preambleLength);
            return new SolutionText(bytes, text, encoding, bytes[..preambleLength]);
        }
        catch (DecoderFallbackException e)
        {
            throw new InvalidDataException($"Кодировка файла решения {Path.GetFileName(path)} не поддерживается.", e);
        }
    }

    public byte[] Render(string text)
    {
        var normalized = Common.NormalizeNewlines(text).Replace("\r", "\n", StringComparison.Ordinal)
            .Replace("\n", NewLine, StringComparison.Ordinal);
        var body = Encoding.GetBytes(normalized);
        return Preamble.Concat(body).ToArray();
    }
}
