using Microsoft.EntityFrameworkCore;
using WebQuanLyKhachSan.Data;
using WebQuanLyKhachSan.Models;

namespace WebQuanLyKhachSan.Services
{
    public class RoomAvailabilityService
    {
        private readonly ApplicationDbContext _context;
        public RoomAvailabilityService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<Room>> GetAvailableRoomsAsync(DateTime checkIn, DateTime checkOut)
        {
            // Tạm thời lấy phòng trống cơ bản. (Có thể nối với bảng Bookings sau để check lịch)
            return await _context.Rooms
                .Where(r => r.Status == "Available" || r.Status == "Trống" || r.Status == "Còn trống")
                .ToListAsync();
        }
    }
}