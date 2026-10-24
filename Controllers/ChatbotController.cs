using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using System.Text;
using System.Text.Json;
using WebQuanLyKhachSan.Data;
using WebQuanLyKhachSan.Models;
using System.Linq;
using System;
using System.Threading.Tasks;

namespace WebQuanLyKhachSan.Controllers
{
    public class ChatbotController : Controller
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IConfiguration _config;
        private readonly IMemoryCache _cache;
        private readonly ApplicationDbContext _context;

        public ChatbotController(IHttpClientFactory httpClientFactory, IConfiguration config, IMemoryCache cache, ApplicationDbContext context)
        {
            _httpClientFactory = httpClientFactory;
            _config = config;
            _cache = cache;
            _context = context;
        }

        [HttpPost]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> Ask([FromBody] ChatRequest req)
        {
            req ??= new ChatRequest();
            if (string.IsNullOrWhiteSpace(req.Message) || string.IsNullOrWhiteSpace(req.SessionId))
            {
                return BadRequest(new { reply = "Yêu cầu không hợp lệ." });
            }

            var username = HttpContext.Session.GetString("Username") ?? "guest";
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            
            var rateLimitKey = $"Chatbot_RL_{ip}_{username}";
            var requestCount = _cache.GetOrCreate(rateLimitKey, entry => {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
                return 0;
            });

            if (requestCount >= 20)
            {
                return Json(new { reply = "Bạn đã đạt giới hạn 20 tin nhắn trong 10 phút. Vui lòng thử lại sau." });
            }
            _cache.Set(rateLimitKey, requestCount + 1, TimeSpan.FromMinutes(10));

            int? userId = null;
            string firstName = "Khách";

            if (username != "guest")
            {
                var user = _context.Users.FirstOrDefault(u => u.Username == username);
                if (user != null)
                {
                    userId = user.UserId;
                    firstName = user.FullName?.Split(' ').LastOrDefault() ?? "Khách";
                }
            }

            try
            {
                var client = _httpClientFactory.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(120);
                
                var botKey = _config["Chatbot:Key"] ?? "vienie-secret-key-123456";
                var baseUrl = _config["Chatbot:BaseUrl"] ?? "http://127.0.0.1:3000";

                client.DefaultRequestHeaders.Clear();
                client.DefaultRequestHeaders.Add("X-Chatbot-Key", botKey);

                var payload = new { message = req.Message, sessionId = req.SessionId, userId = userId, firstName = firstName };
                var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

                var targetUrl = $"{baseUrl.TrimEnd('/')}/chat";
                Console.WriteLine($"[C# LOG] Đang gửi request tới Node.js: {targetUrl}");

                var response = await client.PostAsync(targetUrl, content);
                var responseString = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    Console.WriteLine($"[LỖI NODE.JS TRẢ VỀ] Status Code: {response.StatusCode} | Nội dung: {responseString}");
                    return Json(new { reply = $"Lỗi kết nối AI Service ({response.StatusCode}). Vui lòng thử lại!" });
                }

                return Content(responseString, "application/json");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[LỖI C# EXCEPTION]: {ex.GetType().Name}\n{ex.Message}");
                return Json(new { reply = "Hiện tại Lễ tân Vienie đang bận, bạn vui lòng để lại lời nhắn nhé!" });
            }
        }

        // =======================================================
        // API NỘI BỘ DÀNH RIÊNG CHO NODE.JS CHATBOT ĐỌC GIÁ ĐỘNG AI
        // =======================================================
        [HttpGet]
        [Route("api/chatbot/get-dynamic-rooms")]
        public IActionResult GetDynamicRooms()
        {
            // Lấy tổng số phòng để AI tính tỷ lệ
            int totalRoomsInHotel = _context.Rooms.Count();
            if (totalRoomsInHotel == 0) totalRoomsInHotel = 10;

            var roomGroups = _context.Rooms.ToList()
                .GroupBy(r => r.RoomType)
                .Select(g => new RoomTypeViewModel
                {
                    FirstRoomId = g.FirstOrDefault(r => r.Status == "Trống")?.RoomId ?? g.First().RoomId,
                    RoomType = g.Key,
                    Price = g.First().Price,
                    ImagePath = g.FirstOrDefault(r => !string.IsNullOrEmpty(r.ImagePath))?.ImagePath ?? "",
                    AvailableCount = g.Count(r => r.Status == "Trống")
                }).ToList();

            // Kích hoạt AI tính giá
            foreach (var item in roomGroups)
            {
                item.CalculateDynamicPrice(totalRoomsInHotel);
            }

            // Trả về JSON cho Node.js đọc
            return Json(roomGroups);
        }
    }
}