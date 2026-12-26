using System.Text;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;

namespace Bijou.Trades.Core.Rendering;

/// <summary>Escapes plain text for Markdown, leaving ordinary punctuation readable.</summary>
public static partial class MarkdownText
{
    [GeneratedRegex(@"[\\`*_\[\]<>|~]|&(?=#?\w+;)|(?<=^|\s)#(?=[#\s]|$)")]
    private static partial Regex Special();

    [GeneratedRegex(@"^(\s*)([-+=])", RegexOptions.Multiline)]
    private static partial Regex BulletStart();

    [GeneratedRegex(@"^(\s*\d+)([.)])(?=\s|$)", RegexOptions.Multiline)]
    private static partial Regex NumberStart();

    /// <summary>Escapes text so it renders as written.</summary>
    public static string Escape(string text) =>
        NumberStart().Replace(BulletStart().Replace(Special().Replace(text, @"\$0"), @"$1\$2"), @"$1\$2");

    /// <summary>Lets Liquid templates that produce Markdown escape their output the way HTML templates do.</summary>
    public sealed class Encoder : TextEncoder
    {
        /// <summary>Shared instance.</summary>
        public static readonly Encoder Instance = new();

        /// <inheritdoc/>
        public override int MaxOutputCharactersPerInputCharacter => 2;

        /// <inheritdoc/>
        public override string Encode(string value) => Escape(value);

        /// <inheritdoc/>
        public override void Encode(TextWriter output, string value, int startIndex, int characterCount) =>
            output.Write(Escape(value.Substring(startIndex, characterCount)));

        /// <inheritdoc/>
        public override void Encode(TextWriter output, char[] value, int startIndex, int characterCount) =>
            output.Write(Escape(new string(value, startIndex, characterCount)));

        /// <inheritdoc/>
        public override unsafe int FindFirstCharacterToEncode(char* text, int textLength)
        {
            var match = Special().Match(new string(text, 0, textLength));
            return match.Success ? match.Index : -1;
        }

        /// <inheritdoc/>
        public override unsafe bool TryEncodeUnicodeScalar(int unicodeScalar, char* buffer, int bufferLength, out int numberOfCharactersWritten)
        {
            var text = Escape(new Rune(unicodeScalar).ToString());
            numberOfCharactersWritten = text.Length <= bufferLength ? text.Length : 0;
            for (var i = 0; i < numberOfCharactersWritten; i++)
            {
                buffer[i] = text[i];
            }

            return text.Length <= bufferLength;
        }

        /// <inheritdoc/>
        public override bool WillEncode(int unicodeScalar) => unicodeScalar < 128 && Special().IsMatch(((char)unicodeScalar).ToString());
    }
}
