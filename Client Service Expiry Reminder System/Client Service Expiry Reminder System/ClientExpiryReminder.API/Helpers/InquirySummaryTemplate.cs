using System.Net;
using System.Text;
using ClientExpiryReminder.API.Models;

namespace ClientExpiryReminder.API.Helpers;

/// <summary>One inquiry as listed in the weekly summary.</summary>
public sealed record InquirySummaryItem(
    int Id,
    string ClientName,
    string? ContactPerson,
    string Area,
    string PhoneNumber,
    IReadOnlyList<string> Services,
    InquiryStatus Status,
    DateOnly? NextFollowUpDate,
    string? LastRemark)
{
    public string Number => Inquiry.FormatNumber(Id);
}

/// <summary>What the weekly inquiry summary reports.</summary>
public sealed record InquirySummaryData(
    DateOnly Today,
    int OpenCount,
    int NewLastWeek,
    int ConvertedLastWeek,
    int OpenWithoutFollowUp,
    IReadOnlyList<InquirySummaryItem> FollowUps,
    IReadOnlyList<InquirySummaryItem> ReadyToConvert)
{
    /// <summary>Open inquiries whose next follow-up is before today.</summary>
    public int OverdueCount => FollowUps.Count(f => f.NextFollowUpDate < Today);

    /// <summary>Nothing open and nothing happened in the last week: no summary is sent.</summary>
    public bool IsEmpty => OpenCount == 0 && NewLastWeek == 0 && ConvertedLastWeek == 0;
}

/// <summary>Wording of the weekly inquiry summary (email and phone notification).</summary>
public static class InquirySummaryTemplate
{
    public const string Title = "Weekly inquiry summary";

    /// <summary>Most rows listed per section; the rest are counted ("and 4 more").</summary>
    public const int MaxRows = 25;

    private const string Red = "#b42318";
    private const string Green = "#2e8b3c";

    public static string ServiceLabel(InquiryServiceType type, string? otherDetails) => type switch
    {
        InquiryServiceType.ECMining => "EC-Mining",
        InquiryServiceType.ECConstruction => "EC-Construction",
        InquiryServiceType.Other => string.IsNullOrWhiteSpace(otherDetails) ? "Other" : otherDetails.Trim(),
        _ => type.ToString()
    };

    /// <summary>"5 open · 3 follow-ups due this week (1 overdue) · 2 ready to convert". Also the notification text.</summary>
    public static string Headline(InquirySummaryData d)
    {
        var parts = new List<string> { $"{d.OpenCount} open" };
        if (d.FollowUps.Count > 0)
            parts.Add($"{Plural(d.FollowUps.Count, "follow-up")} due this week" +
                      (d.OverdueCount > 0 ? $" ({d.OverdueCount} overdue)" : ""));
        else
            parts.Add("no follow-ups due this week");
        if (d.ReadyToConvert.Count > 0)
            parts.Add($"{d.ReadyToConvert.Count} ready to convert");
        if (d.NewLastWeek > 0)
            parts.Add($"{d.NewLastWeek} new");
        return string.Join(" · ", parts);
    }

    public static string Subject(InquirySummaryData d)
    {
        var bits = new List<string>();
        if (d.FollowUps.Count > 0)
            bits.Add($"{Plural(d.FollowUps.Count, "follow-up")} due" + (d.OverdueCount > 0 ? $" ({d.OverdueCount} overdue)" : ""));
        if (d.ReadyToConvert.Count > 0)
            bits.Add($"{d.ReadyToConvert.Count} ready to convert");
        if (bits.Count == 0)
            bits.Add($"{Plural(d.OpenCount, "open inquiry", "open inquiries")}");
        return $"{Title}: {string.Join(", ", bits)}";
    }

    /// <summary>The phone notification.</summary>
    public static NotificationContent Push(InquirySummaryData d) => new(Title, Headline(d));

    /// <summary>The email to admins. <paramref name="appUrl"/> is the web app's public address.</summary>
    public static NotificationContent Email(InquirySummaryData d, string appUrl)
    {
        var baseUrl = appUrl.TrimEnd('/');
        var weekEnd = d.Today.AddDays(6);
        var range = $"{NotificationTemplates.FormatDate(d.Today)} to {NotificationTemplates.FormatDate(weekEnd)}";

        // ----- Plain text -----
        var text = new StringBuilder();
        text.Append($"Inquiry summary for {range}.\n\n");
        text.Append($"Open inquiries: {d.OpenCount}\n");
        text.Append($"Follow-ups due this week: {d.FollowUps.Count}");
        if (d.OverdueCount > 0) text.Append($" ({d.OverdueCount} overdue)");
        text.Append('\n');
        text.Append($"Confirmed, ready to convert to client: {d.ReadyToConvert.Count}\n");
        text.Append($"New in the last 7 days: {d.NewLastWeek}\n");
        text.Append($"Converted to clients in the last 7 days: {d.ConvertedLastWeek}\n");

        if (d.FollowUps.Count > 0)
        {
            text.Append("\nFOLLOW-UPS DUE\n");
            foreach (var i in d.FollowUps.Take(MaxRows))
                text.Append($"- {FollowUpWhen(i.NextFollowUpDate!.Value, d.Today)}: {i.Number} {i.ClientName}, " +
                            $"{PhoneNumberHelper.Format(i.PhoneNumber)}, {string.Join(", ", i.Services)}" +
                            (i.LastRemark is null ? "" : $". Last remark: {OneLine(i.LastRemark, 120)}") + "\n");
            if (d.FollowUps.Count > MaxRows) text.Append($"... and {d.FollowUps.Count - MaxRows} more\n");
        }

        if (d.ReadyToConvert.Count > 0)
        {
            text.Append("\nCONFIRMED, READY TO CONVERT TO CLIENT\n");
            foreach (var i in d.ReadyToConvert.Take(MaxRows))
                text.Append($"- {i.Number} {i.ClientName}, {i.Area}, {string.Join(", ", i.Services)}\n");
            if (d.ReadyToConvert.Count > MaxRows) text.Append($"... and {d.ReadyToConvert.Count - MaxRows} more\n");
        }

        if (d.OpenWithoutFollowUp > 0)
            text.Append($"\n{Plural(d.OpenWithoutFollowUp, "open inquiry has", "open inquiries have")} no next follow-up date.\n");
        text.Append($"\nOpen inquiries: {baseUrl}/inquiries");

        // ----- HTML -----
        var html = new StringBuilder();
        html.Append($"<p>Inquiry summary for <b>{range}</b>.</p>");

        html.Append("""<table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="margin:8px 0 16px;border-collapse:separate;border-spacing:6px"><tr>""");
        html.Append(Stat(d.OpenCount, "Open"));
        html.Append(Stat(d.FollowUps.Count, "Follow-ups due", d.OverdueCount > 0 ? $"{d.OverdueCount} overdue" : null));
        html.Append(Stat(d.ReadyToConvert.Count, "Ready to convert"));
        html.Append(Stat(d.NewLastWeek, "New (7 days)"));
        html.Append(Stat(d.ConvertedLastWeek, "Converted (7 days)"));
        html.Append("</tr></table>");

        if (d.FollowUps.Count > 0)
        {
            html.Append(SectionTitle("Follow-ups due this week"));
            html.Append(TableStart("Follow-up", "Inquiry", "Phone", "Services", "Last remark"));
            foreach (var i in d.FollowUps.Take(MaxRows))
            {
                var overdue = i.NextFollowUpDate < d.Today;
                html.Append("<tr>");
                html.Append(Cell($"""<span style="color:{(overdue ? Red : "#1f2937")};font-weight:{(overdue ? 700 : 400)}">{Encode(FollowUpWhen(i.NextFollowUpDate!.Value, d.Today))}</span>""", nowrap: true));
                html.Append(Cell(InquiryLink(i, baseUrl)));
                html.Append(Cell(Encode(PhoneNumberHelper.Format(i.PhoneNumber)), nowrap: true));
                html.Append(Cell(Encode(string.Join(", ", i.Services))));
                html.Append(Cell(i.LastRemark is null ? """<span style="color:#9ca3af">—</span>""" : Encode(OneLine(i.LastRemark, 120))));
                html.Append("</tr>");
            }
            html.Append("</table>");
            if (d.FollowUps.Count > MaxRows)
                html.Append($"""<p style="font-size:13px;color:#6b7280">… and {d.FollowUps.Count - MaxRows} more.</p>""");
        }

        if (d.ReadyToConvert.Count > 0)
        {
            html.Append(SectionTitle("Confirmed, ready to convert to client"));
            html.Append(TableStart("Inquiry", "Area", "Services"));
            foreach (var i in d.ReadyToConvert.Take(MaxRows))
            {
                html.Append("<tr>");
                html.Append(Cell(InquiryLink(i, baseUrl)));
                html.Append(Cell(Encode(i.Area)));
                html.Append(Cell(Encode(string.Join(", ", i.Services))));
                html.Append("</tr>");
            }
            html.Append("</table>");
            if (d.ReadyToConvert.Count > MaxRows)
                html.Append($"""<p style="font-size:13px;color:#6b7280">… and {d.ReadyToConvert.Count - MaxRows} more.</p>""");
        }

        if (d.OpenWithoutFollowUp > 0)
            html.Append($"""<p style="font-size:14px">{Plural(d.OpenWithoutFollowUp, "open inquiry has", "open inquiries have")} no next follow-up date. Set one so it isn't forgotten.</p>""");

        html.Append($"""<p style="margin-top:20px"><a href="{Encode(baseUrl)}/inquiries" style="display:inline-block;background:{Green};color:#ffffff;text-decoration:none;padding:10px 18px;border-radius:8px;font-weight:600">Open inquiries</a></p>""");

        return new NotificationContent(Subject(d), text.ToString(), html.ToString());
    }

    /// <summary>"Overdue since 12-12-2026", "Today", or "Thu 17-12-2026".</summary>
    public static string FollowUpWhen(DateOnly date, DateOnly today) =>
        date < today ? $"Overdue since {NotificationTemplates.FormatDate(date)}"
        : date == today ? "Today"
        : $"{date.DayOfWeek.ToString()[..3]} {NotificationTemplates.FormatDate(date)}";

    private static string Stat(int value, string label, string? note = null) =>
        $"""<td style="background:#f7faf6;border:1px solid #e3e8e1;border-radius:8px;padding:10px;text-align:center;vertical-align:top"><div style="font-size:22px;font-weight:700;color:#1f2937">{value}</div><div style="font-size:12px;color:#6b7280">{Encode(label)}</div>{(note is null ? "" : $"""<div style="font-size:12px;color:{Red};font-weight:600">{Encode(note)}</div>""")}</td>""";

    private static string SectionTitle(string title) =>
        $"""<h3 style="font-size:15px;margin:20px 0 8px;color:#2f5d34">{Encode(title)}</h3>""";

    private static string TableStart(params string[] headers) =>
        """<table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="border-collapse:collapse;font-size:13px">""" +
        "<tr>" + string.Concat(headers.Select(h =>
            $"""<th align="left" style="padding:6px 8px;border-bottom:2px solid #e3e8e1;color:#6b7280;font-weight:600">{Encode(h)}</th>""")) + "</tr>";

    private static string Cell(string html, bool nowrap = false) =>
        $"""<td style="padding:6px 8px;border-bottom:1px solid #eef1ec;vertical-align:top{(nowrap ? ";white-space:nowrap" : "")}">{html}</td>""";

    private static string InquiryLink(InquirySummaryItem i, string baseUrl) =>
        $"""<a href="{Encode(baseUrl)}/inquiries/{i.Id}" style="color:#2f5d34;font-weight:600;text-decoration:none">{Encode(i.ClientName)}</a>""" +
        $"""<div style="color:#6b7280;font-size:12px">{Encode(i.Number)}{(string.IsNullOrWhiteSpace(i.ContactPerson) ? "" : " · " + Encode(i.ContactPerson))}</div>""";

    private static string OneLine(string value, int max)
    {
        var line = string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length <= max ? line : line[..(max - 1)].TrimEnd() + "…";
    }

    private static string Plural(int count, string singular, string? plural = null) =>
        $"{count} {(count == 1 ? singular : plural ?? singular + "s")}";

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
