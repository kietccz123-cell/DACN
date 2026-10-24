using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using WebQuanLyKhachSan.Data;
using WebQuanLyKhachSan.Models;
using WebQuanLyKhachSan.Services;

namespace WebQuanLyKhachSan.Controllers
{
    public class AccountController : Controller
    {
        private readonly ApplicationDbContext _context;

        public AccountController(ApplicationDbContext context)
        {
            _context = context;
        }

        // 1. Hàm kích hoạt khi bấm nút Google ở trang Login
        public IActionResult LoginWithGoogle()
        {
            var properties = new AuthenticationProperties { RedirectUri = Url.Action("GoogleResponse") };
            return Challenge(properties, "Google");
        }

        // 2. Hàm xử lý dữ liệu trả về từ Google
        public async Task<IActionResult> GoogleResponse()
        {
            var result = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            
            if (!result.Succeeded || result.Principal == null)
            {
                return RedirectToAction("Login", "User");
            }

            // Lấy Tên và Email từ tài khoản Google
            var email = result.Principal.FindFirstValue(ClaimTypes.Email);
            var name = result.Principal.FindFirstValue(ClaimTypes.Name);

            if (string.IsNullOrWhiteSpace(email))
            {
                return RedirectToAction("Login", "User");
            }
            email = email.Trim();

            // [BẢO MẬT]: Nhận diện tài khoản theo EMAIL do Google xác thực, KHÔNG theo tên hiển thị
            // (tên hiển thị ai cũng tự đặt được, ví dụ đặt tên "admin" để chiếm tài khoản Admin)
            var user = _context.Users.FirstOrDefault(u => u.Email == email);

            if (user == null && !string.IsNullOrWhiteSpace(name))
            {
                // Tài khoản Google tạo từ phiên bản cũ (chưa lưu Email) -> liên kết lại bằng Email
                user = _context.Users.FirstOrDefault(u =>
                    u.Password == PasswordHasher.GoogleLegacyMarker &&
                    u.Username == name &&
                    u.Role == "Customer" &&
                    (u.Email == null || u.Email == ""));

                if (user != null)
                {
                    user.Email = email;
                    user.Password = PasswordHasher.RandomHashed();
                    _context.SaveChanges();
                }
            }

            if (user == null)
            {
                // Khách mới: tạo tài khoản với tên đăng nhập không trùng và mật khẩu ngẫu nhiên đã băm
                var baseUsername = email.Split('@')[0];
                var username = baseUsername;
                int suffix = 1;
                while (_context.Users.Any(u => u.Username == username))
                {
                    username = $"{baseUsername}{suffix++}";
                }

                user = new User 
                { 
                    Username = username, 
                    Password = PasswordHasher.RandomHashed(), // Không ai đoán được -> chỉ đăng nhập qua Google
                    FullName = string.IsNullOrWhiteSpace(name) ? username : name,
                    Email = email,
                    Role = "Customer" 
                };
                _context.Users.Add(user);
                _context.SaveChanges();
            }

            // Gán thông tin vào Session để đồng bộ với hệ thống đăng nhập thường
            HttpContext.Session.SetString("Username", user.Username);
            HttpContext.Session.SetString("FullName", string.IsNullOrWhiteSpace(user.FullName) ? user.Username : user.FullName);
            HttpContext.Session.SetString("Role", user.Role);
            HttpContext.Session.SetInt32("UserId", user.UserId);
            HttpContext.Session.SetString("UserEmail", email);

            // Đăng nhập xong đưa về trang chủ
            return RedirectToAction("Index", "Home");
        }

        // 3. Hàm Đăng xuất
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            HttpContext.Session.Clear();
            return RedirectToAction("Index", "Home");
        }
    }
}
