using System.Globalization;
using System.Text;

namespace Smartclean.Application.Services.CleanCheck;

// Minimal deterministic PDF using built-in Helvetica and WinAnsi encoding.
// User text is converted to hex strings; it cannot inject PDF commands.
public static class MonthlyReportPdf
{
    public static byte[] Render(IEnumerable<string> lines)
    {
        var formatted = lines.SelectMany(Wrap).ToArray();
        if (formatted.Length == 0) formatted = ["SmartClean – Monatsbericht"];
        var pages = formatted.Chunk(46).ToArray();
        var objects = new List<string> { "<< /Type /Catalog /Pages 2 0 R >>", "", "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>" };
        var pageIds = new List<int>();
        foreach (var page in pages)
        {
            int pageId = objects.Count + 1;
            pageIds.Add(pageId);
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R >> >> /Contents {pageId + 1} 0 R >>");
            var content = new StringBuilder("BT /F1 10 Tf 14 TL 44 788 Td\n");
            foreach (var line in page)
            {
                content.Append('<').Append(Convert.ToHexString(Encoding.Latin1.GetBytes(line))).Append("> Tj T*\n");
            }
            content.Append("ET\n");
            string body = content.ToString();
            objects.Add($"<< /Length {body.Length} >>\nstream\n{body}endstream");
        }
        objects[1] = $"<< /Type /Pages /Count {pageIds.Count} /Kids [{string.Join(' ', pageIds.Select(id => $"{id} 0 R"))}] >>";
        using var buffer = new MemoryStream();
        void Append(string text) => buffer.Write(Encoding.ASCII.GetBytes(text));
        Append("%PDF-1.4\n");
        var offsets = new List<long> { 0 };
        for (int i = 0; i < objects.Count; i++)
        {
            offsets.Add(buffer.Position);
            Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = buffer.Position;
        Append($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        foreach (var offset in offsets.Skip(1))
            Append(offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Append($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return buffer.ToArray();
    }
    private static IEnumerable<string> Wrap(string line)
    {
        line = string.Concat(line.Select(c => char.IsControl(c) ? ' ' : c == '–' ? '-' : c));
        if (line.Length == 0) yield return "";
        for (int i = 0; i < line.Length; i += 83) yield return line.Substring(i, Math.Min(83, line.Length-i));
    }
}
