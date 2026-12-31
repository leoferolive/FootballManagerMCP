using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Web;

namespace FootballManager.Plugin.Http;

// Reads one HTTP/1.x request, as strictly as a server that answers once and closes can: whatever could be read in two
// ways is refused.
internal static class HttpRequestReader
{
    private const string TokenSymbols = "!#$%&'*+-.^_`|~";

    private static readonly byte[] HeadEnd = "\r\n\r\n"u8.ToArray();
    private static readonly byte[] Continue = "HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray();

    /// <summary>The request, or null when the client left before sending all of it.</summary>
    /// <exception cref="RequestRefusedException">The request is malformed, too large or not supported.</exception>
    public static async Task<BridgeRequest?> ReadAsync(Stream stream, IPEndPoint? remote, BridgeHttpOptions options)
    {
        var buffer = new byte[Math.Min(4096, options.MaxHeadBytes)];
        var length = 0;
        int headLength;

        while (true)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(length));

            if (read == 0)
            {
                return null;
            }

            // The end may straddle two reads: look again at the last three bytes of the previous one.
            var from = Math.Max(0, length - (HeadEnd.Length - 1));
            length += read;
            var end = buffer.AsSpan(from, length - from).IndexOf(HeadEnd);

            if (end >= 0)
            {
                headLength = from + end;
                break;
            }

            if (length == buffer.Length)
            {
                if (length >= options.MaxHeadBytes)
                {
                    throw new RequestRefusedException(431, $"The request line and headers are over {options.MaxHeadBytes} bytes.");
                }

                Array.Resize(ref buffer, Math.Min(buffer.Length * 2, options.MaxHeadBytes));
            }
        }

        var request = ParseHead(Encoding.UTF8.GetString(buffer, 0, headLength), remote);
        var bodyLength = BodyLength(request.Headers, options);
        var missing = bodyLength - (length - headLength - HeadEnd.Length);

        if (missing > 0 && request.Headers["Expect"] is { } expect)
        {
            if (!expect.Equals("100-continue", StringComparison.OrdinalIgnoreCase))
            {
                throw new RequestRefusedException(417, "The only expectation supported is 100-continue.");
            }

            await stream.WriteAsync(Continue);
        }

        // Nothing uses the body, but closing with it unread would reset the connection and could lose the answer.
        while (missing > 0)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, missing)));

            if (read == 0)
            {
                return null;
            }

            missing -= read;
        }

        return request;
    }

    private static BridgeRequest ParseHead(string head, IPEndPoint? remote)
    {
        var lines = head.Split("\r\n");
        var requestLine = lines[0].Split(' ');

        if (requestLine.Length != 3 || !IsToken(requestLine[0]) || HasControls(lines[0]))
        {
            throw Malformed("the request line");
        }

        if (requestLine[2] is not ("HTTP/1.1" or "HTTP/1.0"))
        {
            throw requestLine[2].StartsWith("HTTP/", StringComparison.Ordinal)
                ? new RequestRefusedException(505, "Only HTTP/1.1 and HTTP/1.0 are supported.")
                : Malformed("the request line");
        }

        // Through Uri, so the path and the query read as they did with HttpListener (dot segments, percent-encoding).
        if (!requestLine[1].StartsWith('/') || !Uri.TryCreate("http://localhost" + requestLine[1], UriKind.Absolute, out var url))
        {
            throw Malformed("the request target");
        }

        var headers = new NameValueCollection(StringComparer.OrdinalIgnoreCase);

        foreach (var line in lines.Skip(1))
        {
            var separator = line.IndexOf(':');

            // Also refuses a name with a space before the colon and a folded line.
            if (separator <= 0 || !IsToken(line[..separator]) || HasControls(line))
            {
                throw Malformed("a header");
            }

            headers.Add(line[..separator], line[(separator + 1)..].Trim(' ', '\t'));
        }

        if (headers.GetValues("Host") is not { Length: 1 })
        {
            throw new RequestRefusedException(400, "The request needs one Host header.");
        }

        return new BridgeRequest(requestLine[0], url.AbsolutePath, HttpUtility.ParseQueryString(url.Query, Encoding.UTF8), headers, remote);
    }

    private static int BodyLength(NameValueCollection headers, BridgeHttpOptions options)
    {
        if (headers["Transfer-Encoding"] is not null)
        {
            throw new RequestRefusedException(501, "Transfer-Encoding isn't supported: send a Content-Length.");
        }

        if (headers.GetValues("Content-Length") is not { } lengths)
        {
            return 0;
        }

        if (lengths.Length != 1 || !long.TryParse(lengths[0], NumberStyles.None, CultureInfo.InvariantCulture, out var length))
        {
            throw Malformed("the Content-Length");
        }

        return length <= options.MaxBodyBytes
            ? (int)length
            : throw new RequestRefusedException(413, $"The body is over {options.MaxBodyBytes} bytes. The bridge reads the query only.");
    }

    private static RequestRefusedException Malformed(string part)
    {
        return new RequestRefusedException(400, $"Malformed request: {part} can't be read.");
    }

    private static bool IsToken(string text)
    {
        return text.Length > 0 && text.All(character => (character < 128 && char.IsLetterOrDigit(character)) || TokenSymbols.Contains(character));
    }

    private static bool HasControls(string text)
    {
        return text.Any(character => char.IsControl(character) && character != '\t');
    }
}
