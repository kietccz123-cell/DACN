using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using WebQuanLyKhachSan.Data;
using WebQuanLyKhachSan.Models;
using WebQuanLyKhachSan.Services;
using System.Linq;

namespace WebQuanLyKhachSan.Controllers
{
    public class UserController : Controller
    {
        private readonly ApplicationDbContext _context;

        public UserController(ApplicationDbContext context)
        {
            _context = context;
        }

        // 1. Giao diện Đăng ký
        public IActionResult Register() => View();

        [HttpPost]
        public IActionResult Register(User user)
        {
            if (ModelState.IsValid)
            {
                // Kiểm tra xem Username đã tồn tại chưa để tránh lỗi trùng lặp
                var existingUser = _context.Users.Any(u => u.Username == user.Username);
                if (existingUser)
                {
                    ViewBag.Error = "Tên đăng nhập đã tồn tại!";
                    return View(user);
                }

                if (user.Password.Length < 6)
                {
                    ViewBag.Error = "Mật khẩu phải có ít nhất 6 ký tự!";
                    return View(user);
                }

                // Gán vai trò mặc định là khách hàng (không cho phép tự gửi Role/UserId từ form)
                user.Role = "Customer";
                user.UserId = 0;

                // Bảo mật: chỉ lưu mật khẩu đã băm (PBKDF2), không lưu mật khẩu gốc
                user.Password = PasswordHasher.Hash(user.Password);

                _context.Users.Add(user);
                _context.SaveChanges();
                return RedirectToAction("Login");
            }
            return View(user);
        }

        // 2. Giao diện Đăng nhập
        public IActionResult Login() => View();

        [HttpPost]
        public IActionResult Login(string username, string password)
        {
            // Bảo mật: tìm theo tên đăng nhập rồi so khớp với mật khẩu đã băm
            var user = _context.Users.FirstOrDefault(u => u.Username == username);
            if (user != null && PasswordHasher.Verify(password, user.Password))
            {
                // Lưu các thông tin quan trọng vào Session
                HttpContext.Session.SetString("Username", user.Username);
                HttpContext.Session.SetString("FullName", user.FullName ?? user.Username);
                HttpContext.Session.SetString("Role", user.Role);
                HttpContext.Session.SetInt32("UserId", user.UserId);
                
                // Lưu Email vào Session để dùng cho hàm gửi mail khi thanh toán thành công
                if (!string.IsNullOrEmpty(user.Email))
                {
                    HttpContext.Session.SetString("UserEmail", user.Email);
                }

                return RedirectToAction("Index", "Home");
            }

            ViewBag.Error = "Sai tài khoản hoặc mật khẩu!";
            return View();
        }

        // 3. Đăng xuất
        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            return RedirectToAction("Index", "Home");
        }
    }
}