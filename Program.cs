using Microsoft.EntityFrameworkCore;
using WebQuanLyKhachSan.Data;
using WebQuanLyKhachSan.Models;
using WebQuanLyKhachSan.Services; // DÒNG 1: Thêm thư viện gọi Services
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using System.IO;
using System.Linq;
using System;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.secrets.json", optional: true, reloadOnChange: true);

// 1. Cấu hình các dịch vụ (Services)
builder.Services.AddControllersWithViews();

// DÒNG 2: Đăng ký EmailService để Controller có thể sử dụng
builder.Services.AddScoped<IEmailService, EmailService>();

// Cấu hình kết nối SQL Server
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// Cấu hình Session (Để quản lý đăng nhập thông thường)
builder.Services.AddHttpContextAccessor();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

// ============================================================
// CẤU HÌNH ĐĂNG NHẬP GOOGLE
// ============================================================
builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = GoogleDefaults.AuthenticationScheme;
})
.AddCookie(options => {
    options.LoginPath = "/User/Login"; // Nếu chưa đăng nhập mà đặt phòng sẽ đẩy về đây
})
.AddGoogle(options =>
{
    options.ClientId = builder.Configuration["Authentication:Google:ClientId"] ?? "";
    options.ClientSecret = builder.Configuration["Authentication:Google:ClientSecret"] ?? "";
});
// Đăng ký Chatbot & Cache
builder.Services.AddHttpClient();
builder.Services.AddMemoryCache();

// Đăng ký các Services liên quan
builder.Services.AddScoped<UserInsightService>();
builder.Services.AddScoped<RecommendationService>();
builder.Services.AddScoped<RoomAvailabilityService>();

var app = builder.Build();

// 2. Cấu hình Database và Dữ liệu mẫu (Seed Data)
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var context = services.GetRequiredService<ApplicationDbContext>();
    
    context.Database.EnsureCreated();

    // Đảm bảo bảng Reviews và cột DepositAmount luôn tồn tại trong DB hiện tại mà không cần xóa DB
    context.Database.ExecuteSqlRaw(@"
        IF COL_LENGTH('dbo.Bookings', 'DepositAmount') IS NULL
        BEGIN
            ALTER TABLE [dbo].[Bookings] ADD [DepositAmount] decimal(18,2) NOT NULL DEFAULT 0;
        END

        IF OBJECT_ID('dbo.Reviews', 'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[Reviews] (
                [ReviewId] int NOT NULL IDENTITY(1,1),
                [UserId] int NULL,
                [BookingId] int NULL,
                [CustomerName] nvarchar(max) NOT NULL,
                [RoomType] nvarchar(max) NOT NULL,
                [Rating] int NOT NULL,
                [Comment] nvarchar(max) NOT NULL,
                [CreatedAt] datetime2 NOT NULL,
                CONSTRAINT [PK_Reviews] PRIMARY KEY ([ReviewId])
            );
        END

        IF OBJECT_ID('dbo.JobPostings', 'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[JobPostings] (
                [JobId] int NOT NULL IDENTITY(1,1),
                [Title] nvarchar(max) NOT NULL,
                [Shift] nvarchar(max) NOT NULL,
                [Salary] nvarchar(max) NOT NULL,
                [Requirements] nvarchar(max) NOT NULL,
                [IsActive] bit NOT NULL DEFAULT 1,
                [CreatedAt] datetime2 NOT NULL,
                CONSTRAINT [PK_JobPostings] PRIMARY KEY ([JobId])
            );
        END

        IF OBJECT_ID('dbo.JobApplications', 'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[JobApplications] (
                [ApplicationId] int NOT NULL IDENTITY(1,1),
                [JobId] int NULL,
                [JobTitle] nvarchar(max) NOT NULL,
                [ApplicantName] nvarchar(max) NOT NULL,
                [Phone] nvarchar(max) NOT NULL,
                [Email] nvarchar(max) NULL,
                [Note] nvarchar(max) NULL,
                [Status] nvarchar(max) NOT NULL,
                [SubmittedAt] datetime2 NOT NULL,
                CONSTRAINT [PK_JobApplications] PRIMARY KEY ([ApplicationId])
            );
        END
    ");

    // Tạo Admin mặc định
    if (!context.Users.Any(u => u.Username == "admin"))
    {
        context.Users.Add(new User 
        { 
            Username = "admin", 
            Password = PasswordHasher.Hash("123"), // Lưu dạng đã băm (nên đổi mật khẩu mạnh hơn trước khi demo)
            FullName = "Quản Trị Viên Kiệt", 
            Role = "Admin" 
        });
    }

    // Tạo phòng mẫu nếu chưa có
    if (!context.Rooms.Any())
    {
        context.Rooms.AddRange(
            new Room { RoomNumber = "101", RoomType = "Standard", Price = 500000, Status = "Trống" },
            new Room { RoomNumber = "201", RoomType = "Deluxe", Price = 900000, Status = "Trống" },
            new Room { RoomNumber = "VIP01", RoomType = "Suite (VIP)", Price = 2500000, Status = "Trống" }
        );
    }

    // Tạo đánh giá mẫu nếu bảng Reviews chưa có dữ liệu
    if (!context.Reviews.Any())
    {
        context.Reviews.AddRange(
            new Review
            {
                CustomerName = "Nguyễn Minh Tuấn",
                RoomType = "Deluxe",
                Rating = 5,
                Comment = "Phòng rất sạch sẽ, view đẹp, nhân viên lễ tân nhiệt tình hỗ trợ nhận phòng nhanh.",
                CreatedAt = DateTime.Now.AddDays(-3)
            },
            new Review
            {
                CustomerName = "Trần Thu Hà",
                RoomType = "Suite",
                Rating = 5,
                Comment = "Phòng rộng rãi, yên tĩnh, có chỗ đậu xe an toàn, đặt cọc qua VNPay rất tiện lợi!",
                CreatedAt = DateTime.Now.AddDays(-1)
            },
            new Review
            {
                CustomerName = "Lê Hoàng Nam",
                RoomType = "Standard",
                Rating = 4,
                Comment = "Giá hợp lý, có ưu đãi giảm giá tự động rất tốt. Sẽ quay lại lần sau.",
                CreatedAt = DateTime.Now.AddHours(-12)
            }
        );
    }

    // Tạo tin tuyển dụng mẫu nếu bảng JobPostings chưa có dữ liệu
    if (!context.JobPostings.Any())
    {
        context.JobPostings.AddRange(
            new JobPosting
            {
                Title = "Nhân viên Lễ tân",
                Shift = "Ca xoay / Giờ hành chính",
                Salary = "7.500.000 - 10.000.000 ₫/tháng",
                Requirements = "Nhanh nhẹn, lịch sự, giao tiếp tốt, biết sử dụng máy tính cơ bản.",
                IsActive = true,
                CreatedAt = DateTime.Now.AddDays(-5)
            },
            new JobPosting
            {
                Title = "Nhân viên Buồng phòng",
                Shift = "Toàn thời gian (8h - 17h)",
                Salary = "6.500.000 - 8.500.000 ₫/tháng",
                Requirements = "Chăm chỉ, cẩn thận, trung thực, giữ vệ sinh phòng sạch sẽ.",
                IsActive = true,
                CreatedAt = DateTime.Now.AddDays(-3)
            }
        );
    }

    context.SaveChanges();

    // ============================================================
    // BẢO MẬT: TỰ ĐỘNG BĂM CÁC MẬT KHẨU CŨ ĐANG LƯU DẠNG CHỮ THƯỜNG
    // (Người dùng vẫn đăng nhập bằng mật khẩu cũ như bình thường)
    // ============================================================
    var legacyUsers = context.Users.AsEnumerable()
        .Where(u => !PasswordHasher.IsHashed(u.Password) && u.Password != PasswordHasher.GoogleLegacyMarker)
        .ToList();

    if (legacyUsers.Any())
    {
        foreach (var u in legacyUsers)
        {
            // Tài khoản Google cũ dùng chung mật khẩu "GoogleLogin" -> khóa đăng nhập bằng mật khẩu,
            // chỉ cho đăng nhập lại qua Google (sẽ tự liên kết Email ở AccountController)
            u.Password = u.Password == "GoogleLogin"
                ? PasswordHasher.GoogleLegacyMarker
                : PasswordHasher.Hash(u.Password ?? string.Empty);
        }
        context.SaveChanges();
        Console.WriteLine($"[BẢO MẬT] Đã băm lại mật khẩu cho {legacyUsers.Count} tài khoản cũ.");
    }
}

// ============================================================
// TỰ ĐỘNG BẬT NODE.JS CHATBOT KHI CHẠY `dotnet run`
// ============================================================
try
{
    var chatbotDir = Path.Combine(Directory.GetCurrentDirectory(), "hotel-chatbot");
    var chatbotScript = Path.Combine(chatbotDir, "chatbot.js");
    if (File.Exists(chatbotScript))
    {
        bool isPort3000InUse = System.Net.NetworkInformation.IPGlobalProperties
            .GetIPGlobalProperties()
            .GetActiveTcpListeners()
            .Any(ep => ep.Port == 3000);

        if (!isPort3000InUse)
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "node",
                Arguments = "chatbot.js",
                WorkingDirectory = chatbotDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            var nodeProcess = System.Diagnostics.Process.Start(psi);
            if (nodeProcess != null)
            {
                nodeProcess.OutputDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) Console.WriteLine($"[Chatbot AI] {e.Data}"); };
                nodeProcess.ErrorDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) Console.WriteLine($"[Chatbot AI] {e.Data}"); };
                nodeProcess.BeginOutputReadLine();
                nodeProcess.BeginErrorReadLine();

                app.Lifetime.ApplicationStopping.Register(() =>
                {
                    try { if (!nodeProcess.HasExited) nodeProcess.Kill(true); } catch { }
                });
                Console.WriteLine("================================================================");
                Console.WriteLine("[AUTO-START] Đã tự động chạy Node.js Chatbot (Port 3000) ngầm!");
                Console.WriteLine("================================================================");
            }
        }
        else
        {
            Console.WriteLine("[AUTO-START] Node.js Chatbot đã chạy sẵn trên Port 3000.");
        }
    }
}
catch (Exception ex)
{
    Console.WriteLine($"[CẢNH BÁO] Không thể tự bật Node.js Chatbot: {ex.Message}");
}

// 3. Cấu hình Middleware
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseSession(); 
app.UseAuthentication(); 
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
