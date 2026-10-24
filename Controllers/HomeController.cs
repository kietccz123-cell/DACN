using Microsoft.AspNetCore.Mvc;
using WebQuanLyKhachSan.Data;
using WebQuanLyKhachSan.Models;
using Microsoft.AspNetCore.Http;
using System;
using System.Linq;
using System.Collections.Generic;

namespace WebQuanLyKhachSan.Controllers
{
    public class HomeController : Controller
    {
        private readonly ApplicationDbContext _context;

        public HomeController(ApplicationDbContext context)
        {
            _context = context;
        }

        public IActionResult Index(string searchString, string roomType, string status)
        {
            var roomsQuery = _context.Rooms.AsQueryable();

            if (!string.IsNullOrEmpty(searchString))
                roomsQuery = roomsQuery.Where(r => r.RoomNumber.Contains(searchString));

            if (!string.IsNullOrEmpty(roomType))
                roomsQuery = roomsQuery.Where(r => r.RoomType.Contains(roomType));

            if (!string.IsNullOrEmpty(status))
                roomsQuery = roomsQuery.Where(r => r.Status == status);

            ViewBag.CurrentSearch = searchString;
            ViewBag.CurrentType = roomType;
            ViewBag.CurrentStatus = status;

            // GOM NHÓM THÔNG MINH HƠN VÀ LẤY DỮ LIỆU TỒN KHO TỔNG
            // Lấy tổng số lượng phòng của toàn khách sạn để AI tính tỷ lệ lấp đầy chuẩn xác
            int totalRoomsInHotel = _context.Rooms.Count();
            if (totalRoomsInHotel == 0) totalRoomsInHotel = 10; // Tránh lỗi chia cho 0

            var roomGroups = roomsQuery.ToList()
                .GroupBy(r => r.RoomType)
                .Select(g => new RoomTypeViewModel
                {
                    RoomType = g.Key,
                    Price = g.First().Price,
                    ImagePath = g.FirstOrDefault(r => !string.IsNullOrEmpty(r.ImagePath))?.ImagePath ?? "",
                    AvailableCount = g.Count(r => r.Status == "Trống"),
                    AllRoomsInType = g.ToList()
                }).ToList();

            // ==========================================
            // KÍCH HOẠT TRÍ TUỆ NHÂN TẠO (DYNAMIC PRICING)
            // ==========================================
            foreach (var item in roomGroups)
            {
                // Gọi hàm AI đã định nghĩa trong Model, truyền vào tổng số phòng
                item.CalculateDynamicPrice(totalRoomsInHotel);
            }

            // ==========================================
            // LẤY DỮ LIỆU ĐÁNH GIÁ KHÁCH SẠN (REVIEWS)
            // ==========================================
            var reviews = _context.Reviews
                .OrderByDescending(r => r.CreatedAt)
                .ToList();
            ViewBag.Reviews = reviews.Take(6).ToList();
            ViewBag.ReviewCount = reviews.Count;
            ViewBag.AvgRating = reviews.Any() ? Math.Round(reviews.Average(r => r.Rating), 1) : 5.0;

            // ==========================================
            // LẤY DỮ LIỆU TUYỂN DỤNG (JOB POSTINGS)
            // ==========================================
            ViewBag.JobPostings = _context.JobPostings
                .OrderByDescending(j => j.IsActive)
                .ThenByDescending(j => j.CreatedAt)
                .ToList();

            return View(roomGroups); 
        }

        [HttpPost]
        public IActionResult SubmitApplication(int? jobId, string jobTitle, string applicantName, string phone, string? email, string? note)
        {
            if (string.IsNullOrWhiteSpace(applicantName) || string.IsNullOrWhiteSpace(phone))
            {
                TempData["RecruitError"] = "Vui lòng nhập đầy đủ Họ tên và Số điện thoại liên hệ.";
                return Redirect("/Home/Index#recruit-section");
            }

            var app = new JobApplication
            {
                JobId = jobId,
                JobTitle = string.IsNullOrWhiteSpace(jobTitle) ? "Nhân viên Khách sạn" : jobTitle.Trim(),
                ApplicantName = applicantName.Trim(),
                Phone = phone.Trim(),
                Email = email?.Trim(),
                Note = note?.Trim(),
                Status = "Chờ duyệt",
                SubmittedAt = DateTime.Now
            };

            _context.JobApplications.Add(app);
            _context.SaveChanges();

            TempData["RecruitSuccess"] = $"Đã gửi hồ sơ ứng tuyển vị trí \"{app.JobTitle}\" thành công! Bộ phận nhân sự Vienie sẽ liên hệ với bạn sớm nhất.";
            return Redirect("/Home/Index#recruit-section");
        }

        [HttpPost]
        public IActionResult SubmitReview(string customerName, string roomType, int rating, string comment, int? bookingId, string? returnUrl)
        {
            if (string.IsNullOrWhiteSpace(comment))
            {
                TempData["ReviewError"] = "Vui lòng nhập nội dung nhận xét.";
                return Redirect(string.IsNullOrEmpty(returnUrl) ? "/Home/Index#review-section" : returnUrl);
            }

            var username = HttpContext.Session.GetString("Username");
            int? userId = null;
            if (!string.IsNullOrEmpty(username))
            {
                var user = _context.Users.FirstOrDefault(u => u.Username == username);
                if (user != null)
                {
                    userId = user.UserId;
                    if (string.IsNullOrWhiteSpace(customerName))
                    {
                        customerName = !string.IsNullOrWhiteSpace(user.FullName) ? user.FullName : user.Username;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(customerName))
                customerName = "Khách lưu trú";

            if (rating < 1) rating = 1;
            if (rating > 5) rating = 5;

            var review = new Review
            {
                UserId = userId,
                BookingId = bookingId,
                CustomerName = customerName.Trim(),
                RoomType = string.IsNullOrWhiteSpace(roomType) ? "Standard" : roomType.Trim(),
                Rating = rating,
                Comment = comment.Trim(),
                CreatedAt = DateTime.Now
            };

            _context.Reviews.Add(review);
            _context.SaveChanges();

            TempData["ReviewSuccess"] = "Cảm ơn bạn đã gửi đánh giá cho khách sạn Vienie!";
            if (!string.IsNullOrEmpty(returnUrl))
            {
                TempData["Message"] = "Cảm ơn bạn đã gửi đánh giá dịch vụ thành công!";
                return Redirect(returnUrl);
            }
            return Redirect("/Home/Index#review-section");
        }

        public IActionResult SelectRoom(string roomType)
        {
            var rooms = _context.Rooms
                .Where(r => r.RoomType == roomType && r.Status == "Trống")
                .ToList();
            
            ViewBag.RoomTypeName = roomType;
            return View(rooms);
        }

        public IActionResult RoomDetails(int id)
        {
            var room = _context.Rooms.FirstOrDefault(r => r.RoomId == id);
            if (room == null) return NotFound("Không tìm thấy phòng này!");
            return View(room);
        }

        public IActionResult Privacy() => View();
    }
}
