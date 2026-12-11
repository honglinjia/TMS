using System.Net;
using System.Net.Mail;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace TMS.Application;

/// <summary>P4 邮件投递结果：Channel 为 Mock / File / Smtp。</summary>
public record MailDeliveryResult(bool Success, string Channel, string? FilePath, string? Error);

/// <summary>
/// P4 周期报表邮件通道：默认 File 模式生成标准 RFC822 .eml 文件（可交给任意 MTA/SMTP 中继投递），
/// 配置 Mode=Smtp 时直接通过 SMTP 发送；Mode=Mock 保留原演示语义。
/// </summary>
public class MailDeliveryService
{
    private readonly IConfiguration config;

    public MailDeliveryService(IConfiguration configuration) => config = configuration;

    public string Mode
    {
        get
        {
            var v = config["TmsMail:Mode"];
            return string.IsNullOrWhiteSpace(v) ? "File" : v!;
        }
    }

    public string Directory
    {
        get
        {
            var v = config["TmsMail:Directory"];
            var dir = string.IsNullOrWhiteSpace(v) ? "mailout" : v!;
            return Path.IsPathRooted(dir) ? dir : Path.Combine(AppContext.BaseDirectory, dir);
        }
    }

    public string From => config["TmsMail:From"] ?? "tms@example.com";

    public async Task<MailDeliveryResult> SendAsync(string recipients, string subject, string body)
    {
        var tos = (recipients ?? "")
            .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(x => x.Contains('@'))
            .ToArray();
        if (tos.Length == 0)
            return new MailDeliveryResult(false, Mode, null, "MAIL_RECIPIENT_INVALID：收件人邮箱无效");

        if (Mode.Equals("Mock", StringComparison.OrdinalIgnoreCase))
            return new MailDeliveryResult(true, "Mock", null, null);

        if (Mode.Equals("Smtp", StringComparison.OrdinalIgnoreCase))
            return await SendBySmtpAsync(tos, subject, body);

        return await WriteEmlAsync(tos, subject, body);
    }

    private async Task<MailDeliveryResult> SendBySmtpAsync(string[] tos, string subject, string body)
    {
        var host = config["TmsMail:SmtpHost"];
        if (string.IsNullOrWhiteSpace(host))
            return new MailDeliveryResult(false, "Smtp", null, "MAIL_SMTP_HOST_MISSING：未配置 SmtpHost");

        var port = int.TryParse(config["TmsMail:SmtpPort"], out var p) ? p : 587;
        var ssl = bool.TryParse(config["TmsMail:UseSsl"], out var s) && s;
        var timeout = int.TryParse(config["TmsMail:TimeoutMs"], out var t) ? Math.Clamp(t, 1000, 60000) : 5000;
        var user = config["TmsMail:UserName"];
        var password = config["TmsMail:Password"];

#pragma warning disable SYSLIB0014 // SmtpClient 在生产环境应由专用邮件服务替代；此处保留轻量 SMTP 适配
        try
        {
            using var message = new MailMessage
            {
                From = new MailAddress(From),
                Subject = subject,
                Body = body,
                SubjectEncoding = Encoding.UTF8,
                BodyEncoding = Encoding.UTF8
            };
            foreach (var to in tos) message.To.Add(to);
            using var client = new SmtpClient(host, port) { EnableSsl = ssl, Timeout = timeout };
            if (!string.IsNullOrWhiteSpace(user)) client.Credentials = new NetworkCredential(user, password);
            await client.SendMailAsync(message);
            return new MailDeliveryResult(true, "Smtp", null, null);
        }
        catch (Exception ex)
        {
            return new MailDeliveryResult(false, "Smtp", null, $"MAIL_SMTP_ERROR：{ex.Message}");
        }
#pragma warning restore SYSLIB0014
    }

    private async Task<MailDeliveryResult> WriteEmlAsync(string[] tos, string subject, string body)
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            var file = Path.Combine(Directory, $"{DateTime.Now:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}.eml");
            var mime = new StringBuilder()
                .AppendLine($"From: {From}")
                .AppendLine($"To: {string.Join(", ", tos)}")
                .AppendLine($"Subject: =?UTF-8?B?{B64(subject)}?=")
                .AppendLine("MIME-Version: 1.0")
                .AppendLine("Content-Type: text/plain; charset=utf-8")
                .AppendLine("Content-Transfer-Encoding: base64")
                .AppendLine($"Date: {DateTimeOffset.UtcNow:R}")
                .AppendLine($"Message-ID: <{Guid.NewGuid():N}@tms.local>")
                .AppendLine("X-TMS-Channel: file")
                .AppendLine()
                .AppendLine(Wrap(B64(body)))
                .ToString();
            await File.WriteAllTextAsync(file, mime, new UTF8Encoding(false));
            return new MailDeliveryResult(true, "File", file, null);
        }
        catch (Exception ex)
        {
            return new MailDeliveryResult(false, "File", null, $"MAIL_FILE_ERROR：{ex.Message}");
        }
    }

    private static string B64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text ?? ""));

    private static string Wrap(string s) => string.Join("\r\n",
        Enumerable.Range(0, (s.Length + 75) / 76)
            .Select(i => s.Substring(i * 76, Math.Min(76, s.Length - i * 76))));
}
