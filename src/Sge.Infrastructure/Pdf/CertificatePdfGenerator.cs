using System.Globalization;
using System.Text;
using Sge.Application.Abstractions;

namespace Sge.Infrastructure.Pdf;

public sealed class CertificatePdfGenerator : ICertificatePdfGenerator
{
    private const double PageWidth = 842;
    private const double PageHeight = 595;

    public byte[] Generate(string participantName, string eventTitle, string workload, string issueDate, string validationCode)
    {
        var commands = new StringBuilder();
        DrawBackground(commands);
        DrawCornerArtwork(commands);
        DrawFrame(commands);
        DrawInstitutionMark(commands);
        DrawCenteredText(commands, "CERTIFICADO", 45, 416, "F2", "0.02 0.43 0.12", 700);

        DrawCenteredText(commands, "INSTITUTO FEDERAL DE EDUCACAO, CIENCIA E TECNOLOGIA DO", 11, 386, "F1", "0.12 0.12 0.12", 650);
        DrawCenteredText(commands, "CEARA - CAMPUS CEDRO CERTIFICA QUE", 11, 362, "F1", "0.12 0.12 0.12", 650);

        DrawCenteredText(commands, participantName, 31, 306, "F3", "0.02 0.43 0.12", 590, 18);
        DrawLine(commands, 178, 284, 664, 284, "0.38 0.65 0.27", 1.1);

        DrawCenteredText(commands, "PARTICIPOU COM APROVEITAMENTO DO EVENTO", 11, 264, "F1", "0.12 0.12 0.12", 700);

        var eventLines = WrapText(eventTitle, 650, 14);
        var eventY = 241d;
        foreach (var line in eventLines)
        {
            DrawCenteredText(commands, line, 14, eventY, "F2", "0.12 0.12 0.12", 650);
            eventY -= 19;
        }

        var detailY = eventY - 5;
        DrawCenteredText(commands, $"CARGA HORARIA DE {workload} - EMITIDO EM {issueDate}", 10, detailY, "F1", "0.12 0.12 0.12", 690);
        DrawCenteredText(commands, "NO AMBITO DO SISTEMA DE GESTAO DE EVENTOS DO IFCE", 10, detailY - 20, "F1", "0.12 0.12 0.12", 690);

        DrawLine(commands, 284, 114, 558, 114, "0.08 0.31 0.68", 1.1);
        DrawCenteredText(commands, "Coordenacao do Evento", 10, 91, "F2", "0.12 0.12 0.12", 300);
        DrawCenteredText(commands, "IFCE - Campus Cedro", 9, 70, "F1", "0.25 0.25 0.25", 300);
        DrawText(commands, 108, 17, 6, "F1", "0.28 0.34 0.29", $"CODIGO DE VALIDACAO: {validationCode}");

        var streamContent = commands.ToString();
        var streamBytesLen = Encoding.ASCII.GetByteCount(streamContent);

        var objects = new[]
        {
            "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n",
            "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n",
            $"3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageWidth.ToString(CultureInfo.InvariantCulture)} {PageHeight.ToString(CultureInfo.InvariantCulture)}] /Contents 4 0 R /Resources << /Font << /F1 5 0 R /F2 6 0 R /F3 7 0 R >> >> >>\nendobj\n",
            $"4 0 obj\n<< /Length {streamBytesLen} >>\nstream\n{streamContent}endstream\nendobj\n",
            "5 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Times-Roman /Encoding /WinAnsiEncoding >>\nendobj\n",
            "6 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Times-Bold /Encoding /WinAnsiEncoding >>\nendobj\n",
            "7 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Times-Italic /Encoding /WinAnsiEncoding >>\nendobj\n"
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

    private static void DrawBackground(StringBuilder commands)
    {
        commands.AppendLine("q");
        commands.AppendLine($"1 1 1 rg 0 0 {PageWidth.ToString(CultureInfo.InvariantCulture)} {PageHeight.ToString(CultureInfo.InvariantCulture)} re f");
    }

    private static void DrawFrame(StringBuilder commands)
    {
        commands.AppendLine("0.10 0.39 0.19 RG 1.2 w 10 10 822 575 re S");
        DrawLine(commands, 206, 573, 822, 573, "0.75 0.04 0.08", 2.2);
        DrawLine(commands, 822, 573, 822, 222, "0.75 0.04 0.08", 2.2);
        DrawLine(commands, 30, 30, 615, 30, "0.75 0.04 0.08", 2.2);
        DrawLine(commands, 30, 30, 30, 402, "0.75 0.04 0.08", 2.2);
        DrawLine(commands, 615, 18, 842, 246, "0.75 0.04 0.08", 2.2);
    }

    private static void DrawCornerArtwork(StringBuilder commands)
    {
        DrawPolygon(commands, "0.40 0.65 0.29", (12, 424), (12, 582), (205, 582), (104, 482));
        DrawPolygon(commands, "0.02 0.46 0.17", (12, 424), (104, 482), (58, 526));
        DrawPolygon(commands, "0.40 0.65 0.29", (642, 12), (830, 12), (830, 201));
        DrawPolygon(commands, "0.02 0.46 0.17", (830, 12), (830, 126), (736, 165));
        DrawPolygon(commands, "0.40 0.65 0.29", (642, 12), (716, 84), (830, 201));
    }

    private static void DrawInstitutionMark(StringBuilder commands)
    {
        DrawCircle(commands, 164, 548, 6.5, "0.80 0.04 0.22");

        var squares = new (int Column, int Row)[]
        {
            (1, 0), (2, 0),
            (0, 1), (2, 1),
            (0, 2), (1, 2), (2, 2),
            (0, 3), (2, 3),
            (0, 4), (1, 4), (2, 4)
        };
        foreach (var (column, row) in squares)
            DrawFilledRectangle(commands, 160 + column * 15, 525 - row * 15, 12, 12, "0.16 0.43 0.10");

        DrawText(commands, 211, 542, 13, "F2", "0.12 0.20 0.18", "INSTITUTO FEDERAL");
        DrawText(commands, 211, 525, 10, "F1", "0.20 0.39 0.24", "Ceara");
        DrawText(commands, 211, 510, 10, "F1", "0.20 0.39 0.24", "Campus Cedro");
    }

    private static void DrawCenteredText(
        StringBuilder commands,
        string text,
        double fontSize,
        double y,
        string font,
        string color,
        double maxWidth,
        double minFontSize = 8)
    {
        var safeText = ToAscii(text).Trim();
        if (safeText.Length == 0) return;

        var fittedSize = fontSize;
        var estimatedWidth = MeasureText(safeText, fittedSize);
        while (estimatedWidth > maxWidth && fittedSize > minFontSize)
        {
            fittedSize -= 0.5;
            estimatedWidth = MeasureText(safeText, fittedSize);
        }

        var x = (PageWidth - estimatedWidth) / 2;
        DrawText(commands, x, y, fittedSize, font, color, safeText);
    }

    private static void DrawText(StringBuilder commands, double x, double y, double fontSize, string font, string color, string text)
    {
        commands.AppendLine("BT");
        commands.AppendLine($"/{font} {Number(fontSize)} Tf");
        commands.AppendLine($"{color} rg");
        commands.AppendLine($"1 0 0 1 {Number(x)} {Number(y)} Tm");
        commands.AppendLine($"({EscapePdfText(ToAscii(text))}) Tj");
        commands.AppendLine("ET");
    }

    private static void DrawLine(StringBuilder commands, double x1, double y1, double x2, double y2, string color, double width)
    {
        commands.AppendLine($"{color} RG {Number(width)} w {Number(x1)} {Number(y1)} m {Number(x2)} {Number(y2)} l S");
    }

    private static void DrawFilledRectangle(StringBuilder commands, double x, double y, double width, double height, string color)
    {
        commands.AppendLine($"{color} rg {Number(x)} {Number(y)} {Number(width)} {Number(height)} re f");
    }

    private static void DrawPolygon(StringBuilder commands, string color, params (double X, double Y)[] points)
    {
        if (points.Length < 3) return;
        commands.AppendLine($"{color} rg {Number(points[0].X)} {Number(points[0].Y)} m");
        for (var i = 1; i < points.Length; i++)
            commands.AppendLine($"{Number(points[i].X)} {Number(points[i].Y)} l");
        commands.AppendLine("h f");
    }

    private static void DrawCircle(StringBuilder commands, double centerX, double centerY, double radius, string color)
    {
        var control = radius * 0.55228475;
        commands.AppendLine($"{color} rg {Number(centerX + radius)} {Number(centerY)} m");
        commands.AppendLine($"{Number(centerX + radius)} {Number(centerY + control)} {Number(centerX + control)} {Number(centerY + radius)} {Number(centerX)} {Number(centerY + radius)} c");
        commands.AppendLine($"{Number(centerX - control)} {Number(centerY + radius)} {Number(centerX - radius)} {Number(centerY + control)} {Number(centerX - radius)} {Number(centerY)} c");
        commands.AppendLine($"{Number(centerX - radius)} {Number(centerY - control)} {Number(centerX - control)} {Number(centerY - radius)} {Number(centerX)} {Number(centerY - radius)} c");
        commands.AppendLine($"{Number(centerX + control)} {Number(centerY - radius)} {Number(centerX + radius)} {Number(centerY - control)} {Number(centerX + radius)} {Number(centerY)} c h f");
    }

    private static List<string> WrapText(string text, double maxWidth, double fontSize)
    {
        var words = ToAscii(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var lines = new List<string>();
        var current = new StringBuilder();

        foreach (var word in words)
        {
            var candidate = current.Length == 0 ? word : $"{current} {word}";
            if (current.Length > 0 && MeasureText(candidate, fontSize) > maxWidth)
            {
                lines.Add(current.ToString());
                current.Clear();
                current.Append(word);
            }
            else
            {
                if (current.Length > 0) current.Append(' ');
                current.Append(word);
            }
        }

        if (current.Length > 0) lines.Add(current.ToString());
        return lines;
    }

    private static double MeasureText(string text, double fontSize)
    {
        var units = text.Sum(character => character switch
        {
            ' ' => 0.28,
            'I' or 'i' or 'l' or '!' or '.' or ',' or ':' or ';' => 0.28,
            'M' or 'W' => 0.82,
            _ when char.IsUpper(character) => 0.64,
            _ => 0.5
        });
        return units * fontSize;
    }

    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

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
