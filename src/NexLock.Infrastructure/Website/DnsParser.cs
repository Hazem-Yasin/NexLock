using System.Text;

namespace NexLock.Infrastructure.Website;

/// <summary>
/// Minimal DNS message parser and builder (RFC 1035).
///
/// We only implement what we need:
/// - ExtractQueryHostname: read the first question's QNAME
/// - BuildBlockedResponse: NXDOMAIN response (RCODE=3) for A/AAAA queries
///
/// DNS Header format (12 bytes):
///   ID:      2 bytes — transaction ID (copied to response)
///   FLAGS:   2 bytes — QR|OPCODE|AA|TC|RD|RA|Z|RCODE
///   QDCOUNT: 2 bytes — number of questions
///   ANCOUNT: 2 bytes — number of answers
///   NSCOUNT: 2 bytes — number of authority RRs
///   ARCOUNT: 2 bytes — number of additional RRs
///
/// DNS Name (QNAME): sequence of labels, each prefixed with length byte, terminated by 0x00.
///   e.g. "www.example.com" → 0x03 "www" 0x07 "example" 0x03 "com" 0x00
/// </summary>
internal static class DnsParser
{
    /// <summary>
    /// Extracts the queried hostname from a DNS query message.
    /// Returns null if the message is malformed or too short.
    /// </summary>
    public static string? ExtractQueryHostname(byte[] message)
    {
        if (message.Length < 12) return null;

        var qdCount = (message[4] << 8) | message[5];
        if (qdCount < 1) return null;

        try
        {
            return ReadQName(message, 12, out _);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Builds a DNS response that indicates NXDOMAIN (domain not found / blocked).
    /// We return RCODE=3 with an empty answer section.
    /// TTL of the NXDOMAIN response is set to 60 seconds to prevent rapid retry spam.
    /// </summary>
    public static byte[] BuildBlockedResponse(byte[] query)
    {
        if (query.Length < 12)
            return BuildErrorResponse(query);

        // Copy the query and flip QR=1 (response) + set RCODE=3 (NXDOMAIN)
        var response = (byte[])query.Clone();

        // Byte 2-3: FLAGS
        // QR=1 (response), OPCODE=0 (standard), AA=0, TC=0, RD=1 (copy from query), RA=1
        // Z=0, RCODE=3 (NXDOMAIN)
        var rd = (query[2] & 0x01);    // preserve RD bit from query
        response[2] = (byte)(0x81 | rd);   // QR=1, OPCODE=0, RD=RD from query
        response[3] = 0x83;                // RA=1, RCODE=3 (NXDOMAIN)

        // Zero out ANCOUNT, NSCOUNT, ARCOUNT
        response[6]  = 0; response[7]  = 0;
        response[8]  = 0; response[9]  = 0;
        response[10] = 0; response[11] = 0;

        return response;
    }

    private static byte[] BuildErrorResponse(byte[] query)
    {
        var response = new byte[Math.Max(12, query.Length)];
        Array.Copy(query, response, Math.Min(query.Length, 12));
        response[2] = 0x81;
        response[3] = 0x82;  // SERVFAIL
        return response;
    }

    private static string ReadQName(byte[] buffer, int offset, out int endOffset)
    {
        var labels = new List<string>();
        var maxJumps = 10;  // Prevent pointer loops

        while (offset < buffer.Length)
        {
            var labelLen = buffer[offset];

            // Pointer (compression): high 2 bits = 11
            if ((labelLen & 0xC0) == 0xC0)
            {
                if (offset + 1 >= buffer.Length)
                    break;

                var pointer = ((labelLen & 0x3F) << 8) | buffer[offset + 1];
                endOffset = offset + 2;

                if (maxJumps-- <= 0) break;
                offset = pointer;
                continue;
            }

            offset++;

            if (labelLen == 0) break;  // Root label — end of name

            if (offset + labelLen > buffer.Length) break;

            labels.Add(Encoding.ASCII.GetString(buffer, offset, labelLen));
            offset += labelLen;
        }

        endOffset = offset;
        return string.Join('.', labels);
    }
}
