using System.Globalization;
using System.Text;
using Sge.Application.Abstractions;

namespace Sge.Infrastructure.Pdf;

public sealed class CertificatePdfGenerator : ICertificatePdfGenerator
{
    public byte[] Generate(string participantName, string eventTitle, string workload, string issueDate, string validationCode)
    {
        var lines = new[]
        {
            "INSTITUTO FEDERAL DO CEARA - CAMPUS CEDRO",
            "SISTEMA DE GESTAO DE EVENTOS (SGE-IFCE)",
            " ",
            "CERTIFICADO OFICIAL DE PARTICIPACAO",
            " ",
            $"Certificamos que {participantName}",
            $"participou com exito do evento: {eventTitle}",
            $"Carga horaria: {workload}",
            $"Data de emissao: {issueDate}",
            $"Codigo de autenticidade: {validationCode}",
            " ",
            "Verifique a autenticidade deste documento em /aluno/certificados"
        };

        var sb = new StringBuilder();
        sb.AppendLine("BT");
        sb.AppendLine("/F1 13 Tf");
        sb.AppendLine("50 740 Td");
        sb.AppendLine("22 TL");

        for (var i = 0; i < lines.Length; i++)
        {
            var escaped = EscapePdfText(ToAscii(lines[i]));
            sb.AppendLine(i == 0 ? $"({escaped}) Tj" : $"T* ({escaped}) Tj");
        }
        sb.AppendLine("ET");

        var streamContent = sb.ToString();
        var streamBytesLen = Encoding.ASCII.GetByteCount(streamContent);

        var objects = new[]
        {
            "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n",
            "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n",
            "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>\nendobj\n",
            $"4 0 obj\n<< /Length {streamBytesLen} >>\nstream\n{streamContent}endstream\nendobj\n",
            "5 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>\nendobj\n"
        };

        var pdf = new StringBuilder();
        pdf.Append("%PDF-1.4\n");
        var offsets = new List<int> { 0 };

        foreach (var obj in objects)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(pdf.ToString()));
            pdf.Append(obj);
        }

        var xrefOffset = Encoding.ASCII.GetByteCount(pdf.ToString());
        pdf.Append($"xref\n0 {objects.Length + 1}\n");
        pdf.Append("0000000000 65535 f \n");
        for (var i = 1; i < offsets.Count; i++)
        {
            pdf.Append($"{offsets[i].ToString("D10", CultureInfo.InvariantCulture)} 00000 n \n");
        }
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");

        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static string ToAscii(string input)
    {
        var normalized = input.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(ch is >= '\x20' and <= '\x7E' ? ch : ' ');
        }
        return sb.ToString();
    }

    private static string EscapePdfText(string input)
        => input.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
}
