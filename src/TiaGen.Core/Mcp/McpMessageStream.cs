using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace TiaGen.Core.Mcp
{
    /// <summary>
    /// Reads and writes MCP messages as bytes: one JSON document per line, or framed with Content-Length.
    /// </summary>
    /// <remarks>
    /// [INTENT AND RATIONALE] Content-Length counts UTF-8 bytes, so a text reader (which counts characters) loses its place
    /// after the first non-ASCII letter.
    /// </remarks>
    internal sealed class McpMessageStream
    {
        private const string LengthHeader = "Content-Length:";
        private const int MaxMessageBytes = 64 * 1024 * 1024;

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);

        private readonly Stream _input;
        private readonly Stream _output;

        public McpMessageStream(Stream input, Stream output)
        {
            _input = input is BufferedStream || input is MemoryStream ? input : new BufferedStream(input);
            _output = output;
        }

        /// <summary>Returns null at the end of the input.</summary>
        public McpMessage Read()
        {
            while (true)
            {
                byte[] line = ReadLine(out bool tooLong);
                if (tooLong) return Fatal($"Message is longer than {MaxMessageBytes} bytes.", false);
                if (line == null) return null;

                McpMessage message = Decode(line);
                if (message.Error != null) return message;

                message.Text = message.Text.Trim('\uFEFF', ' ', '\t', '\r');
                if (message.Text.Length == 0) continue;

                return message.Text.StartsWith("Content-", StringComparison.OrdinalIgnoreCase)
                    ? ReadFramed(message.Text)
                    : message;
            }
        }

        public void Write(string json, bool useContentLength)
        {
            byte[] body = StrictUtf8.GetBytes(json);
            if (useContentLength)
            {
                byte[] header = Encoding.ASCII.GetBytes($"{LengthHeader} {body.Length}\r\n\r\n");
                _output.Write(header, 0, header.Length);
                _output.Write(body, 0, body.Length);
            }
            else
            {
                _output.Write(body, 0, body.Length);
                _output.WriteByte((byte)'\n');
            }
            _output.Flush();
        }

        private McpMessage ReadFramed(string firstHeader)
        {
            int? length = null;
            string header = firstHeader;
            while (header.Length > 0)
            {
                if (header.StartsWith(LengthHeader, StringComparison.OrdinalIgnoreCase))
                {
                    string value = header.Substring(LengthHeader.Length).Trim();
                    if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) ||
                        parsed > MaxMessageBytes)
                        return Fatal($"Invalid Content-Length '{value}'.", true);
                    length = parsed;
                }

                byte[] line = ReadLine(out bool tooLong);
                if (tooLong) return Fatal("Header is too long.", true);
                if (line == null) return null;
                header = Encoding.ASCII.GetString(line).Trim();
            }

            if (length == null) return Fatal("Header without Content-Length.", true);

            var body = new byte[length.Value];
            int total = 0;
            while (total < body.Length)
            {
                int read = _input.Read(body, total, body.Length - total);
                if (read <= 0) return null;
                total += read;
            }

            McpMessage message = Decode(body);
            message.UsesContentLength = true;
            return message;
        }

        private byte[] ReadLine(out bool tooLong)
        {
            tooLong = false;
            using (var line = new MemoryStream())
            {
                while (true)
                {
                    int next = _input.ReadByte();
                    if (next < 0) return line.Length == 0 ? null : line.ToArray();
                    if (next == '\n') return line.ToArray();
                    if (line.Length >= MaxMessageBytes)
                    {
                        tooLong = true;
                        return null;
                    }
                    line.WriteByte((byte)next);
                }
            }
        }

        private static McpMessage Decode(byte[] bytes)
        {
            try
            {
                return new McpMessage { Text = StrictUtf8.GetString(bytes) };
            }
            catch (DecoderFallbackException)
            {
                return new McpMessage { Error = "Message is not valid UTF-8." };
            }
        }

        private static McpMessage Fatal(string error, bool usesContentLength) =>
            new McpMessage { Error = error, IsFatal = true, UsesContentLength = usesContentLength };
    }
}
