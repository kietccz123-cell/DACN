using Microsoft.AspNetCore.Mvc;
using WebQuanLyKhachSan.Data;
using WebQuanLyKhachSan.Models;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.IO;
using Microsoft.AspNetCore.Http;
using System.Threading.Tasks;
using System;
using WebQuanLyKhachSan.Filters;

namespace WebQuanLyKhachSan.Controllers
{
    [AdminOnly] // Bảo mật: chỉ tài khoản Admin mới vào được toàn bộ trang quản trị
    public class AdminController : Controller
    {
        private readonly ApplicationDbContext _context;

        public AdminController(ApplicationDbContext context)
        {
            _context = context;
        }

        // ==========================================
        // 1. QUẢN LÝ NGƯỜI DÙNG
        // ==========================================
        public IActionResult Users()
        {
            var list = _context.Users.ToList();
            return View(list);
        }

        // ==========================================
        // 2. QUẢN LÝ PHÒNG (ĐÃ NÂNG CẤP SẮP XẾP)
        // ==========================================
        public IActionResult Rooms(string roomType, string status)
        {
            var query = _context.Rooms.AsQueryable();

            // 1. Lọc theo tiêu chí tìm kiếm
            if (!string.IsNullOrEmpty(roomType))
                query = query.Where(r => r.RoomType != null && r.RoomType.Contains(roomType));

            if (!string.IsNullOrEmpty(status))
                query = query.Where(r => r.Status == status);

            ViewBag.CurrentType = roomType;
            ViewBag.CurrentStatus = status;

            // 2. Chuyển dữ liệu về RAM để xử lý cắt chuỗi và sắp xếp
            var roomList = query.AsEnumerable()
                // Ưu tiên 1: Đưa phòng "Trống" lên đầu tiên
                .OrderByDescending(r => r.Status == "Trống") 
                // Ưu tiên 2: Gom nhóm theo Hạng phòng (Deluxe, Standard, VIP...)
                .ThenBy(r => r.RoomType) 
                // Ưu tiên 3: Sắp xếp theo Tầng (Lấy số trước dấu '-')
                .ThenBy(r => 
                {
                    var parts = (r.RoomNumber ?? "").Split('-');
                    return parts.Length > 0 && int.TryParse(parts[0], out int floor) ? floor : 0;
                })
                // Ưu tiên 4: Sắp xếp theo Số thứ tự phòng trên tầng (Lấy số sau dấu '-')
                .ThenBy(r => 
                {
                    var parts = (r.RoomNumber ?? "").Split('-');
                    return parts.Length > 1 && int.TryParse(parts[1], out int roomNum) ? roomNum : 0;
                })
                .ToList();

            return View(roomList);
        }

        public IActionResult CreateRoom() => View();

        [HttpPost]
        public async Task<IActionResult> CreateRoom(Room room, IFormFile? imageUpload)
        {
            if (ModelState.IsValid)
            {
                if (imageUpload != null && imageUpload.Length > 0)
                {
                    var uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images", "rooms");
                    if (!Directory.Exists(uploadsFolder)) Directory.CreateDirectory(uploadsFolder);

                    var uniqueFileName = Guid.NewGuid().ToString() + "_" + imageUpload.FileName;
                    var filePath = Path.Combine(uploadsFolder, uniqueFileName);

                    using (var fileStream = new FileStream(filePath, FileMode.Create))
                    {
                        await imageUpload.CopyToAsync(fileStream);
                    }
                    room.ImagePath = "/images/rooms/" + uniqueFileName;
                }
                else
                {
                    room.ImagePath = "https://images.unsplash.com/photo-1611892440504-42a792e24d32?auto=format&fit=crop&w=800&q=80";
                }

                _context.Rooms.Add(room);
                await _context.SaveChangesAsync();
                return RedirectToAction("Rooms");
            }
            return View(room);
        }
        
        public IActionResult EditRoom(int id) 
        { 
            var room = _context.Rooms.Find(id); 
            if (room == null) return NotFound();
            return View(room); 
        }

        [HttpPost]
        public IActionResult EditRoom(Room room)
        {
            if (ModelState.IsValid) 
            { 
                _context.Rooms.Update(room); 
                _context.SaveChanges(); 
                return RedirectToAction("Rooms"); 
            }
            return View(room);
        }

        public IActionResult DeleteRoom(int id)
        {
            var room = _context.Rooms.Find(id);
            if (room != null) 
            { 
                _context.Rooms.Remove(room); 
                _context.SaveChanges(); 
            }
            return RedirectToAction("Rooms");
        }

        // ==========================================
        // 3. QUẢN LÝ ĐƠN HÀNG (THÊM CHECK-IN/OUT)
        // ==========================================
        public IActionResult Bookings()
        {
            var list = _context.Bookings
                .Include(b => b.User)
                .Include(b => b.Room)
                .OrderByDescending(b => b.CreatedAt)
                .ToList();
            return View(list);
        }

        public IActionResult ConfirmBooking(int id)
        {
            var booking = _context.Bookings.Include(b => b.Room).FirstOrDefault(b => b.BookingId == id);
            if (booking != null)
            {
                decimal total = booking.TotalPrice > 0 ? booking.TotalPrice : (booking.Room?.Price ?? 0);
                bool isDeposit = (booking.BookingStatus != null && booking.BookingStatus.Contains("Cọc"))
                                 || (booking.DepositAmount > 0 && booking.DepositAmount < total);

                booking.BookingStatus = isDeposit ? "Đã đặt cọc (30%)" : "Đã xác nhận";
                if (booking.Room != null) booking.Room.Status = "Đã đặt";
                _context.SaveChanges();
            }
            return RedirectToAction("Bookings");
        }

        // --- TÍNH NĂNG MỚI: NHẬN PHÒNG ---
        public IActionResult CheckInBooking(int id)
        {
            var booking = _context.Bookings.Include(b => b.Room).FirstOrDefault(b => b.BookingId == id);
            if (booking != null && (booking.BookingStatus == "Đã xác nhận" || booking.BookingStatus == "Đã đặt cọc (30%)"))
            {
                booking.BookingStatus = "Đang ở";
                // Đổi trạng thái phòng cho rõ ràng
                if (booking.Room != null) booking.Room.Status = "Đang sử dụng";
                _context.SaveChanges();
            }
            return RedirectToAction("Bookings");
        }

        // --- TÍNH NĂNG MỚI: TRẢ PHÒNG ---
        public IActionResult CheckOutBooking(int id)
        {
            var booking = _context.Bookings.Include(b => b.Room).FirstOrDefault(b => b.BookingId == id);
            if (booking != null && booking.BookingStatus == "Đang ở")
            {
                booking.BookingStatus = "Đã hoàn thành";
                // Khách trả phòng -> Hệ thống tự động giải phóng phòng về trạng thái Trống
                if (booking.Room != null) booking.Room.Status = "Trống";
                _context.SaveChanges();
            }
            return RedirectToAction("Bookings");
        }

        public IActionResult CancelBooking(int id)
        {
            var booking = _context.Bookings.Include(b => b.Room).FirstOrDefault(b => b.BookingId == id);
            if (booking != null)
            {
                booking.BookingStatus = "Đã hủy";
                if (booking.Room != null) booking.Room.Status = "Trống";
                _context.SaveChanges();
            }
            return RedirectToAction("Bookings");
        }

        public IActionResult ConfirmAllBookings()
        {
            var pendingBookings = _context.Bookings.Include(b => b.Room)
                .Where(b => b.BookingStatus == "Chờ xác nhận" || b.BookingStatus == "Chờ xác nhận (Cọc 30%)" || b.BookingStatus == "Chờ thanh toán")
                .OrderBy(b => b.CreatedAt).ToList();

            foreach (var booking in pendingBookings)
            {
                if (booking.Room != null)
                {
                    if (booking.Room.Status != "Đã đặt" && booking.Room.Status != "Đang sử dụng")
                    {
                        decimal total = booking.TotalPrice > 0 ? booking.TotalPrice : (booking.Room?.Price ?? 0);
                        bool isDeposit = (booking.BookingStatus != null && booking.BookingStatus.Contains("Cọc"))
                                         || (booking.DepositAmount > 0 && booking.DepositAmount < total);

                        booking.BookingStatus = isDeposit ? "Đã đặt cọc (30%)" : "Đã xác nhận";
                        booking.Room.Status = "Đã đặt"; 
                    }
                    else
                    {
                        booking.BookingStatus = "Không còn phòng vui lòng chọn phòng khác";
                    }
                }
            }
            _context.SaveChanges();
            return RedirectToAction("Bookings");
        }

        public IActionResult CancelAllBookings()
        {
            var pendingBookings = _context.Bookings
                .Where(b => b.BookingStatus == "Chờ xác nhận" || b.BookingStatus == "Chờ xác nhận (Cọc 30%)" || b.BookingStatus == "Chờ thanh toán").ToList();

            foreach (var booking in pendingBookings) booking.BookingStatus = "Đã hủy";
            _context.SaveChanges();
            return RedirectToAction("Bookings");
        }

        public IActionResult DeleteBooking(int id)
        {
            var booking = _context.Bookings.Find(id);
            if (booking != null)
            {
                _context.Bookings.Remove(booking);
                _context.SaveChanges();
            }
            return RedirectToAction("Bookings");
        }

        public IActionResult DeleteAllCancelledBookings()
        {
            var cancelledBookings = _context.Bookings
                .Where(b => b.BookingStatus == "Đã hủy" || (b.BookingStatus != null && b.BookingStatus.Contains("Không còn phòng")))
                .ToList();

            if (cancelledBookings.Any())
            {
                _context.Bookings.RemoveRange(cancelledBookings);
                _context.SaveChanges();
            }
            return RedirectToAction("Bookings");
        }

        // ==========================================
        // 4. BÁO CÁO DOANH THU 
        // ==========================================
        public IActionResult Reports(DateTime? startDate, DateTime? endDate)
        {
            // Update luồng Report: Bao gồm cả đơn "Đã hoàn thành" vào doanh thu
            var query = _context.Bookings.Include(b => b.Room)
                .Where(b => b.Room != null && (b.BookingStatus == "Đã xác nhận" || b.BookingStatus == "Đã đặt cọc (30%)" || b.BookingStatus == "Đang ở" || b.BookingStatus == "Thành công" || b.BookingStatus == "Đã hoàn thành"));

            if (startDate.HasValue) query = query.Where(b => b.CreatedAt >= startDate.Value);
            if (endDate.HasValue) query = query.Where(b => b.CreatedAt < endDate.Value.AddDays(1));

            var bookings = query.ToList();
            ViewBag.TotalRevenue = bookings.Sum(b => b.Room?.Price ?? 0);
            ViewBag.TotalBookings = bookings.Count;
            ViewBag.StartDate = startDate?.ToString("yyyy-MM-dd");
            ViewBag.EndDate = endDate?.ToString("yyyy-MM-dd");

            var reportData = bookings.GroupBy(b => b.Room!.RoomType)
                .Select(g => new { 
                    RoomType = g.Key, 
                    Count = g.Count(), 
                    SubTotal = g.Sum(x => x.Room?.Price ?? 0) 
                }).ToList();

            return View(reportData);
        }

        // ==========================================
        // 5. QUẢN LÝ TUYỂN DỤNG (TIN TUYỂN DỤNG & HỒ SƠ ỨNG VIÊN)
        // ==========================================
        public IActionResult Recruitments()
        {
            ViewBag.JobPostings = _context.JobPostings
                .OrderByDescending(j => j.IsActive)
                .ThenByDescending(j => j.CreatedAt)
                .ToList();

            var applications = _context.JobApplications
                .OrderByDescending(a => a.SubmittedAt)
                .ToList();

            return View(applications);
        }

        [HttpPost]
        public IActionResult CreateJobPosting(string title, string shift, string salary, string requirements)
        {
            if (!string.IsNullOrWhiteSpace(title))
            {
                _context.JobPostings.Add(new JobPosting
                {
                    Title = title.Trim(),
                    Shift = string.IsNullOrWhiteSpace(shift) ? "Toàn thời gian / Ca xoay" : shift.Trim(),
                    Salary = string.IsNullOrWhiteSpace(salary) ? "Thỏa thuận" : salary.Trim(),
                    Requirements = string.IsNullOrWhiteSpace(requirements) ? "Chăm chỉ, trung thực, có trách nhiệm." : requirements.Trim(),
                    IsActive = true,
                    CreatedAt = DateTime.Now
                });
                _context.SaveChanges();
            }
            return RedirectToAction("Recruitments");
        }

        public IActionResult ToggleJobPosting(int id)
        {
            var job = _context.JobPostings.Find(id);
            if (job != null)
            {
                job.IsActive = !job.IsActive;
                _context.SaveChanges();
            }
            return RedirectToAction("Recruitments");
        }

        public IActionResult DeleteJobPosting(int id)
        {
            var job = _context.JobPostings.Find(id);
            if (job != null)
            {
                _context.JobPostings.Remove(job);
                _context.SaveChanges();
            }
            return RedirectToAction("Recruitments");
        }

        public IActionResult UpdateApplicationStatus(int id, string status)
        {
            var app = _context.JobApplications.Find(id);
            if (app != null && !string.IsNullOrWhiteSpace(status))
            {
                app.Status = status;
                _context.SaveChanges();
            }
            return RedirectToAction("Recruitments");
        }

        public IActionResult DeleteApplication(int id)
        {
            var app = _context.JobApplications.Find(id);
            if (app != null)
            {
                _context.JobApplications.Remove(app);
                _context.SaveChanges();
            }
            return RedirectToAction("Recruitments");
        }
    }
}