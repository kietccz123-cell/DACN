using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebQuanLyKhachSan.Data;
using WebQuanLyKhachSan.Filters;
using WebQuanLyKhachSan.Models;
using WebQuanLyKhachSan.Services;

namespace WebQuanLyKhachSan.Controllers
{
    [Route("api/chatbot")]
    [ApiController]
    [RequireChatbotKey]
    public class ChatbotApiController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly UserInsightService _insightService;
        private readonly RecommendationService _recommendationService;
        private readonly RoomAvailabilityService _availabilityService;

        public ChatbotApiController(
            ApplicationDbContext context,
            UserInsightService insightService,
            RecommendationService recommendationService,
            RoomAvailabilityService availabilityService)
        {
            _context = context;
            _insightService = insightService;
            _recommendationService = recommendationService;
            _availabilityService = availabilityService;
        }

        [HttpGet("rooms")]
        public async Task<IActionResult> SearchRooms([FromQuery] DateTime? checkIn, [FromQuery] DateTime? checkOut, [FromQuery] decimal? maxPrice, [FromQuery] string? roomType)
        {
            List<Room> candidateRooms;
            if (checkIn.HasValue && checkOut.HasValue)
            {
                candidateRooms = await _availabilityService.GetAvailableRoomsAsync(checkIn.Value, checkOut.Value);
            }
            else
            {
                candidateRooms = await _context.Rooms
                    .Where(r => r.Status == "Available" || r.Status == "Trống" || r.Status == "Còn trống")
                    .ToListAsync();
            }

            if (!string.IsNullOrEmpty(roomType))
            {
                candidateRooms = candidateRooms.Where(r => r.RoomType != null && r.RoomType.Contains(roomType, StringComparison.OrdinalIgnoreCase)).ToList();
            }
            if (maxPrice.HasValue)
            {
                candidateRooms = candidateRooms.Where(r => r.Price <= maxPrice.Value).ToList();
            }

            var grouped = candidateRooms
                .GroupBy(r => r.RoomType ?? "Standard")
                .Select(g => g.First())
                .ToList();

            int nights = (checkIn.HasValue && checkOut.HasValue && checkOut.Value > checkIn.Value)
                ? (int)(checkOut.Value - checkIn.Value).TotalDays : 1;

            var result = grouped.Select(r => new {
                roomId = r.RoomId,
                roomType = r.RoomType,
                pricePerNight = r.Price,
                total = BookingPricing.Calculate(r.Price, nights),
                imagePath = r.ImagePath,
                link = $"/Booking/BookNow/{r.RoomId}"
            });

            return Ok(result);
        }

        [HttpGet("quote")]
        public async Task<IActionResult> GetQuote([FromQuery] int roomId, [FromQuery] DateTime checkIn, [FromQuery] DateTime checkOut)
        {
            var room = await _context.Rooms.FirstOrDefaultAsync(r => r.RoomId == roomId);
            if (room == null) return NotFound(new { error = "Không tìm thấy phòng" });

            int nights = checkOut > checkIn ? (int)(checkOut - checkIn).TotalDays : 1;
            decimal total = BookingPricing.Calculate(room.Price, nights);

            return Ok(new {
                roomId = room.RoomId,
                roomType = room.RoomType,
                pricePerNight = room.Price,
                nights = nights,
                total = total,
                imagePath = room.ImagePath,
                link = $"/Booking/BookNow/{room.RoomId}"
            });
        }

        [HttpGet("profile")]
        public async Task<IActionResult> GetProfile([FromQuery] int? userId)
        {
            if (!userId.HasValue) return BadRequest(new { error = "Cần đăng nhập" });
            var profile = await _insightService.GetProfileAsync(userId.Value);
            return Ok(profile);
        }

        [HttpGet("recommend")]
        public async Task<IActionResult> RecommendRooms([FromQuery] int? userId, [FromQuery] DateTime? checkIn, [FromQuery] DateTime? checkOut, [FromQuery] decimal? budget)
        {
            var recs = await _recommendationService.RecommendAsync(userId, checkIn, checkOut, budget, 3);
            int nights = (checkIn.HasValue && checkOut.HasValue && checkOut.Value > checkIn.Value)
                ? (int)(checkOut.Value - checkIn.Value).TotalDays : 1;

            var result = recs.Select(r => new {
                roomId = r.Room.RoomId,
                roomType = r.Room.RoomType,
                pricePerNight = r.Room.Price,
                total = BookingPricing.Calculate(r.Room.Price, nights),
                imagePath = r.Room.ImagePath,
                score = r.Score,
                reason = r.Reasons != null && r.Reasons.Any() ? string.Join(", ", r.Reasons) : "Gợi ý phù hợp",
                link = $"/Booking/BookNow/{r.Room.RoomId}"
            });

            return Ok(result);
        }

        [HttpGet("vouchers")]
        public async Task<IActionResult> GetVouchers([FromQuery] int? userId)
        {
            if (!userId.HasValue) return BadRequest(new { error = "Cần đăng nhập" });
            var vouchers = await _recommendationService.SuggestVouchersAsync(userId.Value);
            return Ok(vouchers.Select(v => new {
                code = v.Code,
                discountPercent = v.DiscountPercent,
                maxDiscountAmount = v.MaxDiscountAmount,
                expiryDate = v.ExpiryDate,
                usageLimit = v.UsageLimit,
                usedCount = v.UsedCount,
                isActive = v.IsActive
            }));
        }
    }
}