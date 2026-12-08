using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using Sge.Application.Abstractions;
using Sge.Application.DTOs;

namespace Sge.Infrastructure.Reports;

public sealed class PerformanceReportExporter : IPerformanceReportExporter
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public byte[] GenerateCsv(PerformanceDashboardDto dashboard)
    {
        var sb = new StringBuilder();
        sb.Append('\uFEFF');

        sb.AppendLine("Título;Professor responsável;Categoria;Data;Situação;Local;Vagas;Inscrições ativas;Confirmados;Pendentes;Presenças;Comparecimento (%);Ocupação (%);Tipo de ocupação");
        foreach (var item in dashboard.Events)
        {
            var organizerName = string.IsNullOrWhiteSpace(item.OrganizerName) ? "Não informado" : item.OrganizerName;
            var values = new[]
            {
                item.Title,
                organizerName,
                item.Category,
                item.StartDate.ToString("dd/MM/yyyy", PtBr),
                item.Status,
                item.Location,
                item.TotalSlots.ToString(PtBr),
                item.Registrations.ToString(PtBr),
                item.ConfirmedParticipants.ToString(PtBr),
                item.PendingRegistrations.ToString(PtBr),
                item.AttendanceCount.ToString(PtBr),
                item.AttendanceRate.ToString("N1", PtBr),
                GetExportOccupancyRate(item).ToString("N1", PtBr),
                item.Status == "Cancelado" ? "Histórica" : "Operacional"
            };
            sb.AppendLine(string.Join(';', values.Select(EscapeCsv)));
        }

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    public byte[] GenerateXlsx(PerformanceDashboardDto dashboard, string title)
    {
        using var workbook = new XLWorkbook();

        var summary = workbook.Worksheets.Add("Indicadores");
        summary.Cell(1, 1).Value = title;
        summary.Range(1, 1, 1, 2).Merge();
        summary.Range(1, 1, 1, 2).Style.Font.Bold = true;
        summary.Range(1, 1, 1, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#006A38");
        summary.Range(1, 1, 1, 2).Style.Font.FontColor = XLColor.White;

        var summaryRows = new[]
        {
            ("Eventos", dashboard.TotalEvents),
            ("Eventos futuros", dashboard.UpcomingEvents),
            ("Eventos realizados", dashboard.CompletedEvents),
            ("Inscrições ativas", dashboard.TotalRegistrations),
            ("Participantes confirmados", dashboard.ConfirmedParticipants),
            ("Inscrições pendentes", dashboard.PendingRegistrations),
            ("Presenças registradas", dashboard.AttendanceCount),
            ("Taxa de comparecimento", (double)dashboard.AttendanceRate),
            ("Taxa de ocupação operacional", (double)dashboard.OccupancyRate)
        };

        for (var i = 0; i < summaryRows.Length; i++)
        {
            var row = i + 3;
            summary.Cell(row, 1).Value = summaryRows[i].Item1;
            summary.Cell(row, 2).Value = summaryRows[i].Item2;
        }
        summary.Range(2, 1, 2, 2).Style.Font.Bold = true;
        summary.Columns().AdjustToContents();

        var eventsSheet = workbook.Worksheets.Add("Eventos");
        var headers = new[]
        {
            "Título", "Professor responsável", "Categoria", "Data", "Situação", "Local", "Vagas",
            "Inscrições ativas", "Confirmados", "Pendentes", "Presenças", "Comparecimento (%)", "Ocupação (%)", "Tipo de ocupação"
        };
        WriteHeader(eventsSheet, headers);

        for (var i = 0; i < dashboard.Events.Count; i++)
        {
            var item = dashboard.Events[i];
            var organizerName = string.IsNullOrWhiteSpace(item.OrganizerName) ? "Não informado" : item.OrganizerName;
            var row = i + 2;
            eventsSheet.Cell(row, 1).Value = item.Title;
            eventsSheet.Cell(row, 2).Value = organizerName;
            eventsSheet.Cell(row, 3).Value = item.Category;
            eventsSheet.Cell(row, 4).Value = item.StartDate.ToString("dd/MM/yyyy", PtBr);
            eventsSheet.Cell(row, 5).Value = item.Status;
            eventsSheet.Cell(row, 6).Value = item.Location;
            eventsSheet.Cell(row, 7).Value = item.TotalSlots;
            eventsSheet.Cell(row, 8).Value = item.Registrations;
            eventsSheet.Cell(row, 9).Value = item.ConfirmedParticipants;
            eventsSheet.Cell(row, 10).Value = item.PendingRegistrations;
            eventsSheet.Cell(row, 11).Value = item.AttendanceCount;
            eventsSheet.Cell(row, 12).Value = (double)item.AttendanceRate;
            eventsSheet.Cell(row, 13).Value = (double)GetExportOccupancyRate(item);
            eventsSheet.Cell(row, 14).Value = item.Status == "Cancelado" ? "Histórica" : "Operacional";
        }

        eventsSheet.RangeUsed()?.SetAutoFilter();
        eventsSheet.Columns().AdjustToContents();

        var trendSheet = workbook.Worksheets.Add("Evolução");
        WriteHeader(trendSheet, new[] { "Período", "Inscrições ativas", "Confirmados", "Pendentes", "Presenças" });
        for (var i = 0; i < dashboard.RegistrationTrend.Count; i++)
        {
            var item = dashboard.RegistrationTrend[i];
            var row = i + 2;
            trendSheet.Cell(row, 1).Value = item.Period;
            trendSheet.Cell(row, 2).Value = item.Registrations;
            trendSheet.Cell(row, 3).Value = item.ConfirmedParticipants;
            trendSheet.Cell(row, 4).Value = item.PendingRegistrations;
            trendSheet.Cell(row, 5).Value = item.AttendanceCount;
        }
        trendSheet.RangeUsed()?.SetAutoFilter();
        trendSheet.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void WriteHeader(IXLWorksheet sheet, IReadOnlyList<string> headers)
    {
        for (var i = 0; i < headers.Count; i++)
        {
            var cell = sheet.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#006A38");
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        }
        sheet.Row(1).Height = 22;
    }

    private static decimal GetExportOccupancyRate(EventPerformanceDto item) =>
        item.Status == "Cancelado"
            ? item.TotalSlots > 0
                ? Math.Round(item.ConfirmedParticipants * 100m / item.TotalSlots, 1)
                : 0m
            : item.OccupancyRate;

    private static string EscapeCsv(string value)
    {
        var normalized = value.Replace("\r", " ").Replace("\n", " ");
        if (normalized.Contains('"') || normalized.Contains(';') || normalized.Contains(','))
            return $"\"{normalized.Replace("\"", "\"\"")}\"";
        return normalized;
    }
}
