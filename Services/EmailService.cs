using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using MimeKit.Text;
using Microsoft.Extensions.Configuration;
using System;
using System.Threading.Tasks;

namespace WebQuanLyKhachSan.Services
{
    public class EmailService : IEmailService
    {
        private readonly IConfiguration _config;

        public EmailService(IConfiguration config)
        {
            _config = config;
        }

        public async Task SendEmailAsync(string email, string subject, string htmlMessage)
        {
            using var smtp = new SmtpClient();
            try
            {
                // Đọc an toàn từ appsettings.json, có giá trị dự phòng nếu thiếu
                var senderEmail = _config["EmailSettings:SenderEmail"] ?? "hotelvienie@gmail.com";
                var senderName = _config["EmailSettings:SenderName"] ?? "Hotel Vienie";
                var password = _config["EmailSettings:Password"] ?? "etutqqbfqjxwwrmk";
                var host = _config["EmailSettings:MailServer"] ?? "smtp.gmail.com";
                
                var portStr = _config["EmailSettings:MailPort"] ?? "587";
                if (!int.TryParse(portStr, out int port))
                {
                    port = 587;
                }

                var emailMessage = new MimeMessage();
                emailMessage.From.Add(new MailboxAddress(senderName, senderEmail));
                emailMessage.To.Add(MailboxAddress.Parse(email));
                emailMessage.Subject = subject;
                emailMessage.Body = new TextPart(TextFormat.Html) { Text = htmlMessage };

                var socketOption = (port == 465) ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
                await smtp.ConnectAsync(host, port, socketOption);
                await smtp.AuthenticateAsync(senderEmail, password);
                await smtp.SendAsync(emailMessage);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Lỗi tiến trình gửi mail: {ex.Message}");
            }
            finally
            {
                if (smtp.IsConnected)
                {
                    await smtp.DisconnectAsync(true);
                }
            }
        }
    }
}