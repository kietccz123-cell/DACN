using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Security.Cryptography;
using System.Text;

namespace WebQuanLyKhachSan.Filters
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public class RequireChatbotKeyAttribute : Attribute, IAsyncActionFilter
    {
        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var config = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
            var expectedKey = config["Chatbot:Key"];
            var hasHeader = context.HttpContext.Request.Headers.TryGetValue("X-Chatbot-Key", out var providedKeyHeader);

            if (string.IsNullOrEmpty(expectedKey))
            {
                Console.WriteLine("[Chatbot Auth Lỗi] C# không tìm thấy Chatbot:Key trong appsettings.json!");
                context.Result = new UnauthorizedObjectResult(new { error = "Chưa cấu hình Chatbot:Key trên C#" });
                return;
            }

            if (!hasHeader || string.IsNullOrEmpty(providedKeyHeader))
            {
                Console.WriteLine("[Chatbot Auth Lỗi] Node.js không gửi header X-Chatbot-Key sang!");
                context.Result = new UnauthorizedObjectResult(new { error = "Thiếu X-Chatbot-Key Header" });
                return;
            }

            var expectedBytes = Encoding.UTF8.GetBytes(expectedKey);
            var providedBytes = Encoding.UTF8.GetBytes(providedKeyHeader.ToString());

            if (expectedBytes.Length != providedBytes.Length || !CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes))
            {
                Console.WriteLine($"[Chatbot Auth Lỗi] Key không khớp! C# cần: '{expectedKey}', nhưng Node gửi: '{providedKeyHeader}'");
                context.Result = new UnauthorizedObjectResult(new { error = "X-Chatbot-Key không hợp lệ" });
                return;
            }

            Console.WriteLine("[Chatbot Auth Success] Xác thực thành công, cho phép Node.js lấy dữ liệu!");
            
            // Cho phép request chạy tiếp vào Action Method trong Controller
            await next();
        }
    }
}