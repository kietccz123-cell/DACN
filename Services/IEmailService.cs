using System.Threading.Tasks;

namespace WebQuanLyKhachSan.Services
{
    public interface IEmailService
    {
        Task SendEmailAsync(string email, string subject, string htmlMessage);
    }
}