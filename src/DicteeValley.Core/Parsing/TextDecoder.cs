using System;
using System.Text;

namespace DicteeValley.Core.Parsing
{
    /// <summary>Decodes word-file bytes forgivingly: UTF-8 (with or without BOM), UTF-16 with BOM, else Windows-1252.</summary>
    public static class TextDecoder
    {
        /// <summary>Windows-1252 code points for bytes 0x80–0x9F (the only range which differs from Latin-1).</summary>
        private static readonly char[] Cp1252High =
        {
            '€', '�', '‚', 'ƒ', '„', '…', '†', '‡',
            'ˆ', '‰', 'Š', '‹', 'Œ', '�', 'Ž', '�',
            '�', '‘', '’', '“', '”', '•', '–', '—',
            '˜', '™', 'š', '›', 'œ', '�', 'ž', 'Ÿ'
        };

        /// <summary>Decode file bytes to text.</summary>
        /// <param name="bytes">The raw file content.</param>
        /// <param name="encodingUsed">The name of the encoding which was used, for logging.</param>
        /// <returns>The decoded text (never null).</returns>
        public static string Decode(byte[]? bytes, out string encodingUsed)
        {
            if (bytes == null || bytes.Length == 0)
            {
                encodingUsed = "empty";
                return string.Empty;
            }

            // Byte-order marks first: Notepad's "Unicode" options write UTF-16.
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                if (TryStrictUtf8(bytes, 3, out string withBom))
                {
                    encodingUsed = "UTF-8 (BOM)";
                    return withBom;
                }
            }
            else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                encodingUsed = "UTF-16 LE";
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            }
            else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                encodingUsed = "UTF-16 BE";
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            }
            else if (TryStrictUtf8(bytes, 0, out string utf8))
            {
                encodingUsed = "UTF-8";
                return utf8;
            }

            // Invalid UTF-8 means an "ANSI" save from Notepad: decode as Windows-1252 by hand, so we do not depend
            // on code-page providers being present in the game's bundled runtime.
            var sb = new StringBuilder(bytes.Length);
            foreach (byte b in bytes)
                sb.Append(b >= 0x80 && b <= 0x9F ? Cp1252High[b - 0x80] : (char)b);
            encodingUsed = "Windows-1252 (fallback)";
            return sb.ToString();
        }

        /// <summary>Decode as UTF-8, failing instead of producing replacement characters.</summary>
        /// <param name="bytes">The bytes to decode.</param>
        /// <param name="offset">Where to start (to skip a BOM).</param>
        /// <param name="text">The decoded text on success.</param>
        /// <returns>True if the bytes are valid UTF-8.</returns>
        private static bool TryStrictUtf8(byte[] bytes, int offset, out string text)
        {
            try
            {
                text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes, offset, bytes.Length - offset);
                return true;
            }
            catch (ArgumentException)
            {
                text = string.Empty;
                return false;
            }
        }
    }
}
