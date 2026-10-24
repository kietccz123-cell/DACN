using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace WebQuanLyKhachSan.Filters
{
    /// <summary>
    /// Chỉ cho phép tài khoản có Role = "Admin" (lưu trong Session phía server) truy cập.
    /// - Chưa đăng nhập  -> chuyển về trang Đăng nhập.
    /// - Không phải Admin -> trả về lỗi 403.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public class AdminOnlyAttribute : ActionFilterAttribute
    {
        public override void OnActionExecuting(ActionExecutingContext context)
        {
            var session = context.HttpContext.Session;
            var username = session.GetString("Username");
            var role = session.GetString("Role");

            if (string.IsNullOrEmpty(username))
            {
                context.Result = new RedirectToActionResult("Login", "User", null);
                return;
            }

            if (role != "Admin")
            {
                context.Result = new ContentResult
                {
                    StatusCode = StatusCodes.Status403Forbidden,
                    ContentType = "text/html; charset=utf-8",
                    Content = "<div style='font-family:Arial,sans-serif;text-align:center;margin-top:80px'>"
                            + "<h2 style='color:#DC2626'>403 - Bạn không có quyền truy cập trang này</h2>"
                            + "<p>Chức năng chỉ dành cho Quản trị viên.</p>"
                            + "<a href='/'>Quay lại trang chủ</a></div>"
                };
                return;
            }

            base.OnActionExecuting(context);
        }
    }
}

