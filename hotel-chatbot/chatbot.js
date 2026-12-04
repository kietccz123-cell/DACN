import dns from 'dns';
dns.setDefaultResultOrder('ipv4first');

import dotenv from 'dotenv';
dotenv.config();

import http from 'http';
import fs from 'fs';
import path from 'path';
import { GoogleGenerativeAI } from '@google/generative-ai';
import { fileURLToPath } from 'url';
import { dirname } from 'path';

const __filename = fileURLToPath(import.meta.url);
const __dirname = dirname(__filename);

const genAI = new GoogleGenerativeAI(process.env.GEMINI_API_KEY);
const PRIMARY_MODEL = process.env.GEMINI_MODEL || "gemini-3.8-flash";

const chatModel = genAI.getGenerativeModel({ model: PRIMARY_MODEL });

const ASPNET_BASE = process.env.ASPNET_BASE_URL || 'http://127.0.0.1:5194';
const CHATBOT_KEY = process.env.CHATBOT_KEY || 'vienie-secret-key-123456';

// ==========================================
// 1. ĐỌC TÀI LIỆU KNOWLEDGE LOCAL
// ==========================================
let hotelKnowledgeText = "";

function loadKnowledgeLocal() {
    try {
        const kbFile = path.join(__dirname, 'knowledge', 'hotel_info.md');
        if (fs.existsSync(kbFile)) {
            hotelKnowledgeText = fs.readFileSync(kbFile, 'utf-8');
            console.log('[Chatbot AI] Đã nạp tài liệu hotel_info.md thành công.');
        }
    } catch (e) {
        console.error('[Chatbot AI] Không thể đọc hotel_info.md:', e.message);
    }
}

const withTimeout = (promise, ms = 4000) => {
    return Promise.race([
        promise,
        new Promise((_, reject) => setTimeout(() => reject(new Error("Timeout")), ms))
    ]);
};

// ==========================================
// 2. KẾT NỐI LẤY DỮ LIỆU THỰC TẾ TỪ C# ASP.NET & SQL SERVER
// ==========================================
async function fetchApi(endpoint, params) {
    const url = new URL(ASPNET_BASE + endpoint);
    if (params) {
        Object.keys(params).forEach(key => {
            if (params[key] !== undefined && params[key] !== null && params[key] !== '') {
                url.searchParams.append(key, params[key]);
            }
        });
    }
    try {
        const res = await withTimeout(fetch(url, { headers: { "X-Chatbot-Key": CHATBOT_KEY } }), 2500);
        if (!res.ok) return { error: `HTTP ${res.status}` };
        const data = await res.json();
        return Array.isArray(data) ? { result: data } : data;
    } catch (err) {
        return { error: "Mất kết nối tới máy chủ C#" };
    }
}

function mapDynamicRoomToCard(r, defaultReason = "Phù hợp yêu cầu") {
    const pct = Number(r.priceChangePercent || 0);
    const pctText = r.priceChangeText || (pct > 0 ? `+${pct}%` : (pct < 0 ? `${pct}%` : ""));
    let reason = defaultReason;
    if (r.aiLabel) {
        reason = pct < 0 ? `🔥 Trợ lý AI: ${r.aiLabel}` : `💡 Trợ lý AI: ${r.aiLabel}`;
    }
    return {
        roomId: Number(r.firstRoomId || r.roomId || 0),
        roomType: r.roomType,
        originalPrice: Number(r.price || 0),
        pricePerNight: Number(r.finalPrice || r.price || 0),
        priceChangePercent: pct,
        priceChangeText: pctText,
        availableCount: Number(r.availableCount ?? 1),
        total: Number(r.finalPrice || r.price || 0),
        imagePath: r.imagePath || "",
        reason: reason
    };
}

function formatVnd(amount) {
    return Number(amount || 0).toLocaleString('vi-VN') + 'đ';
}

// ==========================================
// 3. QUẢN LÝ PHIÊN CHAT (SESSION TRÍ NHỚ)
// ==========================================
const sessions = new Map();
function getSessionHistory(sessionId) {
    if (!sessions.has(sessionId)) sessions.set(sessionId, { turns: [], lastActive: Date.now() });
    const session = sessions.get(sessionId);
    session.lastActive = Date.now();
    return session.turns;
}

// ==========================================
// 4. BỘ TRẢ LỜI TRỰC TIẾP SIÊU TỐC DỰA TRÊN DỮ LIỆU SQL THỰC TẾ (< 20ms)
// ==========================================
function tryDirectHotelAnswer(message, liveRooms, liveVouchers, userId) {
    const msg = message.toLowerCase().trim();

    // 1. Hỏi về Voucher / Mã giảm giá / Code khuyến mãi (BẢO MẬT THEO TÀI KHOẢN)
    if (/(voucher|mã\s*giảm|code|phiếu\s*giảm|mã\s*khuyến\s*mãi|mã\s*ưu\s*đãi)/i.test(msg)) {
        // Nếu khách CHƯA đăng nhập -> Tuyệt đối không khai mã Code ra ngoài để tránh lộ voucher nội bộ / lỗ tiền
        if (!userId) {
            const discountedRooms = (liveRooms || []).filter(r => r.priceChangePercent < 0 || r.pricePerNight < r.originalPrice);
            const autoSaleNote = discountedRooms.length > 0
                ? `\n\n💡 Tuy nhiên, không cần mã Voucher thì hiện tại hệ thống vẫn đang **giảm giá trực tiếp trên phòng** cho tất cả khách: ${discountedRooms.map(r => `Phòng **${r.roomType}** (giảm ${Math.abs(r.priceChangePercent)}%, chỉ còn ${formatVnd(r.pricePerNight)}/đêm)`).join(', ')} ạ!`
                : '';
            return `Dạ, các mã **Voucher giảm giá** của Khách sạn Vienie được áp dụng riêng theo từng hạng tài khoản khách hàng (Thành viên mới, Khách thân thiết, Khách VIP) nên em xin phép không công khai mã đại trà để đảm bảo quyền lợi ạ.\n\n👉 Anh/chị vui lòng **Đăng nhập tài khoản** trên góc phải website rồi nhắn lại giúp em, hệ thống sẽ kiểm tra và gửi đúng mã Voucher mà tài khoản của anh/chị được phép sử dụng nhé!${autoSaleNote}`;
        }

        const now = new Date();
        // Lọc các voucher đang hoạt động và loại bỏ các mã nội bộ/bí mật (PRIVATE/INTERNAL) nếu có
        const activeVouchers = (liveVouchers || []).filter(v => {
            const notExpired = !v.expiryDate || new Date(v.expiryDate) >= now;
            const hasRemaining = (v.usageLimit ?? 1) > (v.usedCount ?? 0);
            const isSecretCode = /^(SECRET|INTERNAL|PRIVATE|ADMIN)/i.test(v.code || '');
            return (v.isActive ?? true) && notExpired && hasRemaining && !isSecretCode;
        });

        if (activeVouchers.length > 0) {
            const voucherLines = activeVouchers.map(v => {
                const exp = v.expiryDate ? new Date(v.expiryDate).toLocaleDateString('vi-VN') : 'Không thời hạn';
                const remaining = (v.usageLimit || 0) - (v.usedCount || 0);
                return `• Mã **${v.code}**: Giảm **${v.discountPercent}%** (tối đa ${formatVnd(v.maxDiscountAmount)}) – Còn ${remaining} lượt, HSD: ${exp}`;
            }).join('\n');
            return `Dạ, em đã kiểm tra tài khoản của anh/chị! Hiện tại tài khoản của mình đủ điều kiện áp dụng ${activeVouchers.length} mã Voucher ưu đãi sau ạ:\n${voucherLines}\n\nAnh/chị chỉ cần nhập mã này vào ô "Mã giảm giá (Voucher)" ở trang Đặt phòng để được trừ tiền trực tiếp nhé!`;
        } else {
            const discountedRooms = (liveRooms || []).filter(r => r.priceChangePercent < 0 || r.pricePerNight < r.originalPrice);
            if (discountedRooms.length > 0) {
                const roomDiscountStr = discountedRooms.map(r => `${r.roomType} (đang giảm ${Math.abs(r.priceChangePercent)}%, chỉ còn ${formatVnd(r.pricePerNight)}/đêm)`).join(', ');
                return `Dạ, hiện tại tài khoản của anh/chị chưa có mã Voucher rời nào khả dụng hoặc các mã đã hết lượt. Tuy nhiên, hệ thống AI đang giảm giá trực tiếp trên giá phòng cho: ${roomDiscountStr} ạ!`;
            }
            return `Dạ, hiện tại tài khoản của anh/chị chưa có mã Voucher rời nào đang mở. Tuy nhiên khách sạn vẫn thường xuyên áp dụng ưu đãi giảm giá tự động trực tiếp trên các hạng phòng tùy theo khung giờ ạ!`;
        }
    }

    // 2. Hỏi về Tiền cọc 30% (tính con số cụ thể từ giá phòng thực tế trong DB)
    if (/(tiền\s*cọc|30%|cọc\s*bao\s*nhiêu|tính\s*tiền\s*cọc|cọc\s*thế\s*nào|đặt\s*cọc|mức\s*cọc)/i.test(msg)) {
        if (liveRooms && liveRooms.length > 0) {
            const askVip = /(\bvip\b)/i.test(msg);
            const askSuite = /(\bsuite\b)/i.test(msg);
            const askDeluxe = /(deluxe|cao\s*cấp)/i.test(msg);
            const askStd = /(standard|tiêu\s*chuẩn|thường)/i.test(msg);

            if (askVip || askSuite || askDeluxe || askStd) {
                const target = liveRooms.find(r =>
                    (askVip && /vip/i.test(r.roomType)) ||
                    (askSuite && /suite/i.test(r.roomType)) ||
                    (askDeluxe && /deluxe/i.test(r.roomType)) ||
                    (askStd && /standard/i.test(r.roomType))
                );
                if (target) {
                    const deposit = Math.round(target.pricePerNight * 0.3);
                    const remain = target.pricePerNight - deposit;
                    return `Dạ, hạng phòng **${target.roomType}** hiện có giá ${formatVnd(target.pricePerNight)}/đêm. Tiền đặt cọc 30% để giữ phòng là **${formatVnd(deposit)}/đêm** ạ. Phần 70% còn lại (${formatVnd(remain)}) anh/chị sẽ thanh toán tại quầy lễ tân khi nhận phòng nhé!`;
                }
            }

            const breakdown = liveRooms.map(r => {
                const dep = Math.round(r.pricePerNight * 0.3);
                return `• Phòng **${r.roomType}** (giá ${formatVnd(r.pricePerNight)}/đêm) 👉 Cọc 30% là: **${formatVnd(dep)}/đêm**`;
            }).join('\n');

            return `Dạ, tiền cọc giữ phòng được tính bằng **30% tổng giá trị đơn đặt phòng**. Cụ thể với mức giá hiện tại của khách sạn:\n${breakdown}\n\n70% số tiền còn lại anh/chị sẽ thanh toán trực tiếp tại quầy lễ tân khi nhận phòng ạ!`;
        }
        return "Dạ, tiền đặt cọc giữ phòng 30% được tính bằng: Tổng tiền phòng × 30% ạ. 70% còn lại thanh toán tại quầy lễ tân khi nhận phòng ạ!";
    }

    // 3. Hỏi về Đặt tối đa mấy phòng / còn bao nhiêu phòng trống
    if (/(mấy\s*phòng|bao\s*nhiêu\s*phòng|tối\s*đa|nhiều\s*phòng|đặt\s*gộp|đoàn|nhóm)/i.test(msg)) {
        if (liveRooms && liveRooms.length > 0) {
            const totalAvail = liveRooms.reduce((sum, r) => sum + (r.availableCount || 0), 0);
            const detailAvail = liveRooms.map(r => `${r.roomType}: còn ${r.availableCount} phòng`).join(', ');
            return `Dạ, khách sạn không giới hạn số phòng tối đa trong 1 đơn đặt — anh/chị có thể đặt gộp toàn bộ số phòng đang còn trống của khách sạn trong 1 lần đặt ạ! Hiện tại khách sạn đang có tổng cộng **${totalAvail} phòng trống** (${detailAvail}). Anh/chị chỉ cần tích chọn các phòng muốn đặt gộp tại trang Đặt phòng và áp dụng chung mã Voucher nhé!`;
        }
        return "Dạ, hệ thống Khách sạn Vienie cho phép anh/chị đặt gộp nhiều phòng cùng lúc trong một đơn đặt (tối đa bằng tổng số phòng còn trống thực tế của khách sạn), rất tiện lợi cho đoàn hoặc gia đình và áp dụng chung được mã Voucher ạ!";
    }

    // 4. Hỏi về Phòng đang TĂNG GIÁ / GIẢM GIÁ / Định giá động (AI Dynamic Pricing)
    if (/(tăng\s*giá|lên\s*giá|đắt\s*lên|phòng.*tăng)/i.test(msg)) {
        if (liveRooms && liveRooms.length > 0) {
            const increasedRooms = liveRooms.filter(r => r.priceChangePercent > 0 || r.pricePerNight > r.originalPrice);
            const discountedRooms = liveRooms.filter(r => r.priceChangePercent < 0 || r.pricePerNight < r.originalPrice);
            if (increasedRooms.length > 0) {
                const incList = increasedRooms.map(r =>
                    `• Phòng **${r.roomType}**: Tăng **+${r.priceChangePercent}%** (Giá gốc ${formatVnd(r.originalPrice)} 👉 Hiện tại: **${formatVnd(r.pricePerNight)}/đêm** – Lý do: *Nhu cầu đặt cao / sắp hết phòng*, còn ${r.availableCount} phòng)`
                ).join('\n');
                const altNote = discountedRooms.length > 0
                    ? `\n\n💡 Nếu anh/chị muốn tối ưu chi phí, hiện hệ thống AI đang **trợ giá giảm ${Math.abs(discountedRooms[0].priceChangePercent)}%** cho các hạng phòng: ${discountedRooms.map(r => `**${r.roomType}** (chỉ còn ${formatVnd(r.pricePerNight)}/đêm)`).join(', ')} ạ!`
                    : '';
                return `Dạ, theo hệ thống **AI Định giá động (Dynamic Pricing)** thời gian thực của Khách sạn Vienie, hiện đang có **${increasedRooms.length} hạng phòng điều chỉnh tăng giá** do lượng đặt cao:\n${incList}${altNote}`;
            }
            return "Dạ, hiện tại không có hạng phòng nào bị tăng giá đâu ạ! Tất cả các phòng đang giữ giá gốc hoặc được AI ưu đãi giảm giá từ 5% - 15% đó ạ.";
        }
    }

    if (/(phòng.*giảm\s*giá|đang\s*giảm|hạ\s*giá|phòng.*khuyến\s*mãi|phòng.*ưu\s*đãi|sale)/i.test(msg) && !/(voucher|mã\s*giảm|code)/i.test(msg)) {
        if (liveRooms && liveRooms.length > 0) {
            const discountedRooms = liveRooms.filter(r => r.priceChangePercent < 0 || r.pricePerNight < r.originalPrice);
            if (discountedRooms.length > 0) {
                const decList = discountedRooms.map(r =>
                    `• Phòng **${r.roomType}**: Giảm **${Math.abs(r.priceChangePercent)}%** (Giá gốc ${formatVnd(r.originalPrice)} 👉 Chỉ còn: **${formatVnd(r.pricePerNight)}/đêm** – Còn ${r.availableCount} phòng)`
                ).join('\n');
                return `Dạ, hiện tại hệ thống **AI Dynamic Pricing** đang tự động giảm giá trực tiếp cho **${discountedRooms.length} hạng phòng** sau đây ạ:\n${decList}\n\nAnh/chị có thể bấm vào thẻ phòng bên dưới để đặt ngay với mức giá ưu đãi này nhé!`;
            }
            return "Dạ, hiện tại chưa có hạng phòng nào đang trong khung giờ giảm giá tự động, nhưng anh/chị có thể áp dụng mã Voucher khi đặt phòng nhé!";
        }
    }

    // 4b. Hỏi phòng nào đang HOT nhất / Bán chạy nhất / Rẻ nhất / Đắt nhất / Còn trống
    if (/(hot\s*nhất|bán\s*chạy|đặt\s*nhiều|phổ\s*biến|ưa\s*chuộng|nổi\s*bật)/i.test(msg)) {
        if (liveRooms && liveRooms.length > 0) {
            const hotRoom = liveRooms.find(r => /deluxe/i.test(r.roomType)) || liveRooms.find(r => r.priceChangePercent > 0) || liveRooms[0];
            return `Dạ, hạng phòng **${hotRoom.roomType}** hiện đang là hạng phòng **Hot nhất & được đặt nhiều nhất** tại Khách sạn Vienie (được hệ thống AI Dynamic Pricing ghi nhận nhu cầu cao, giá hiện tại **${formatVnd(hotRoom.pricePerNight)}/đêm**, hiện chỉ còn **${hotRoom.availableCount} phòng trống**) nhờ không gian rộng rãi, giường đôi êm ái và view đẹp ạ! Anh/chị xem thẻ phòng ngay bên dưới để đặt giữ chỗ nhé!`;
        }
    }

    if (/(rẻ\s*nhất|thấp\s*nhất|tiết\s*kiệm|bình\s*dân)/i.test(msg)) {
        if (liveRooms && liveRooms.length > 0) {
            const cheapest = [...liveRooms].sort((a, b) => a.pricePerNight - b.pricePerNight)[0];
            const dep = Math.round(cheapest.pricePerNight * 0.3);
            return `Dạ, hạng phòng tiết kiệm nhất hiện tại là phòng **${cheapest.roomType}** với mức giá chỉ **${formatVnd(cheapest.pricePerNight)}/đêm** (đặt cọc giữ phòng 30% chỉ **${formatVnd(dep)}**, hiện còn **${cheapest.availableCount} phòng trống**), vẫn được trang bị đầy đủ tiện nghi miễn phí ạ!`;
        }
    }

    if (/(đắt\s*nhất|xịn\s*nhất|sang\s*nhất|cao\s*cấp\s*nhất)/i.test(msg)) {
        if (liveRooms && liveRooms.length > 0) {
            const luxury = [...liveRooms].sort((a, b) => b.pricePerNight - a.pricePerNight)[0];
            return `Dạ, hạng phòng đẳng cấp và sang trọng bậc nhất của khách sạn là phòng **${luxury.roomType}** (giá hiện tại **${formatVnd(luxury.pricePerNight)}/đêm**, còn **${luxury.availableCount} phòng trống**), có không gian cực rộng, bồn tắm nằm cao cấp, áo choàng tắm, minibar và đầy đủ đặc quyền VIP ạ!`;
        }
    }

    if (/(phòng.*còn\s*trống|còn\s*phòng.*trống|phòng\s*nào\s*trống|có\s*những\s*phòng\s*nào|danh\s*sách\s*phòng|còn\s*phòng\s*không)/i.test(msg)) {
        if (liveRooms && liveRooms.length > 0) {
            const totalAvail = liveRooms.reduce((sum, r) => sum + (r.availableCount || 0), 0);
            const listStr = liveRooms.map(r => {
                const tag = r.priceChangePercent < 0
                    ? ` *(Giảm ${Math.abs(r.priceChangePercent)}% còn **${formatVnd(r.pricePerNight)}/đêm**)*`
                    : (r.priceChangePercent > 0 ? ` *(Tăng +${r.priceChangePercent}% lên **${formatVnd(r.pricePerNight)}/đêm** do cầu cao)*` : ` (**${formatVnd(r.pricePerNight)}/đêm**)`);
                return `• Phòng **${r.roomType}**: Còn **${r.availableCount} phòng trống**${tag}`;
            }).join('\n');
            return `Dạ, tính theo thời gian thực (Realtime Availability), Khách sạn Vienie hiện đang có tổng cộng **${totalAvail} phòng trống** thuộc ${liveRooms.length} hạng phòng sau:\n${listStr}\n\nAnh/chị xem chi tiết hình ảnh và bấm đặt ngay ở các thẻ phòng bên dưới nhé!`;
        }
    }

    // 4c. Hỏi về Giá phòng cụ thể / Bảng giá
    if (/(giá\s*bao\s*nhiêu|bao\s*nhiêu\s*tiền|bảng\s*giá|giá\s*phòng|giá\s*các\s*phòng|giá\s*sao|giá\s*động|dynamic\s*pricing)/i.test(msg)) {
        if (liveRooms && liveRooms.length > 0) {
            const priceList = liveRooms.map(r => {
                const changeTag = r.priceChangePercent < 0
                    ? ` *(Đang giảm ${Math.abs(r.priceChangePercent)}% từ ${formatVnd(r.originalPrice)})*`
                    : (r.priceChangePercent > 0 ? ` *(Đang tăng +${r.priceChangePercent}% từ ${formatVnd(r.originalPrice)} do nhu cầu cao)*` : '');
                return `• Phòng **${r.roomType}**: **${formatVnd(r.pricePerNight)}/đêm**${changeTag} – Còn ${r.availableCount} phòng trống`;
            }).join('\n');
            return `Dạ, em gửi anh/chị bảng giá phòng thời gian thực (đã áp dụng AI Dynamic Pricing) tại Khách sạn Vienie ạ:\n${priceList}\n\nAnh/chị ưng ý hạng phòng nào để em hỗ trợ thông tin chi tiết nhé!`;
        }
    }

    // 5. Hỏi về Tiện ích phòng / Dịch vụ / Khăn tắm / Kem đánh răng / Bồn tắm / Dịch vụ thêm
    if (/(dịch\s*vụ|tiện\s*ích|tiện\s*nghi|trang\s*bị|nội\s*thất|đặc\s*quyền|khăn\s*tắm|khăn|kem\s*đánh\s*răng|kem|đánh\s*răng|dầu\s*gội|sữa\s*tắm|bàn\s*chải|bồn\s*tắm|máy\s*sấy|áo\s*choàng|minibar|đồ\s*dùng|trong\s*phòng|có\s*gì)/i.test(msg)) {
        if (/(vip|suite)/i.test(msg)) {
            return "Dạ, phòng VIP / Suite tại Khách sạn Vienie được trang bị sẵn và miễn phí đầy đủ tiện nghi cao cấp gồm: Bộ khăn tắm cotton cao cấp (thay mới mỗi ngày), bộ vệ sinh cá nhân (kem đánh răng, bàn chải, dầu gội, sữa tắm), bồn tắm nằm thư giãn view đẹp, áo choàng tắm, máy sấy tóc, ấm siêu tốc, minibar, trà & cà phê cùng 2 chai nước suối miễn phí mỗi ngày ạ. Ngoài ra khi đặt phòng, anh/chị có thể tích chọn thêm khăn tắm bổ sung (20k), kem đánh răng thêm (15k), nước ngọt (30k) hoặc ăn sáng buffet (100k) nhé!";
        } else if (/(deluxe)/i.test(msg)) {
            return "Dạ, phòng Deluxe tại Vienie có không gian rộng rãi, giường đôi êm ái, bàn làm việc, view đẹp và trang bị sẵn miễn phí: Khăn tắm sạch, bộ kem đánh răng & bàn chải, dầu gội sữa tắm, máy sấy tóc, bình đun siêu tốc và nước suối miễn phí ạ!";
        }
        return "Dạ, tất cả các phòng tại Khách sạn Vienie (Standard, Deluxe, Suite, VIP) đều có sẵn miễn phí: Khăn tắm sạch mỗi ngày, bộ đồ vệ sinh cá nhân (kem đánh răng, bàn chải, dầu gội, sữa tắm), máy điều hòa, tivi, nước nóng lạnh và nước suối. Riêng phòng VIP / Suite có thêm bồn tắm nằm cao cấp, áo choàng tắm, máy sấy tóc và minibar ạ!";
    }

    // 6. Hỏi giờ Check-in / Check-out
    if (/(nhận\s*phòng|trả\s*phòng|check\s*in|check\s*out|mấy\s*giờ)/i.test(msg)) {
        return "Dạ, giờ nhận phòng (Check-in) tiêu chuẩn tại Khách sạn Vienie là từ 14:00 và giờ trả phòng (Check-out) là trước 12:00 trưa ạ. Nếu anh/chị cần nhận phòng sớm hoặc trả trễ, cứ báo trước với lễ tân qua số 0914 161 843 để bên em hỗ trợ sắp xếp nhé!";
    }

    // 7. Bãi giữ xe / Wifi
    if (/(xe|bãi\s*đỗ|bãi\s*giữ|ô\s*tô|xe\s*máy|wifi|mạng|internet)/i.test(msg)) {
        return "Dạ, khách sạn có bãi đỗ xe máy và ô tô rộng rãi, hoàn toàn miễn phí, có bảo vệ trực trông coi 24/24; cùng hệ thống WiFi tốc độ cao miễn phí phủ sóng toàn bộ các phòng nghỉ ạ!";
    }

    // 8. Hotline / Liên hệ / Địa chỉ
    if (/(hotline|số\s*điện\s*thoại|sđt|liên\s*hệ|zalo|email|địa\s*chỉ|ở\s*đâu)/i.test(msg)) {
        return "Dạ, anh/chị có thể liên hệ trực tiếp với quầy lễ tân Khách sạn Vienie 24/7 qua Hotline/Zalo: 0914 161 843 hoặc Email: tranvandangbudop@gmail.com ạ!";
    }

    // 9. Đổi phòng / Hủy phòng
    if (/(hủy\s*phòng|đổi\s*phòng|hoàn\s*tiền|hủy\s*đơn)/i.test(msg)) {
        return "Dạ, anh/chị có thể tự thao tác Đổi sang phòng trống khác hoặc Gửi yêu cầu hủy đơn trực tiếp ngay tại mục 'Lịch sử đặt phòng' trên thanh menu của website (khi đơn chưa check-in) rất nhanh chóng ạ!";
    }

    // 10. Tuyển dụng
    if (/(tuyển\s*dụng|việc\s*làm|xin\s*việc|nộp\s*hồ\s*sơ|ứng\s*tuyển|lương)/i.test(msg)) {
        return "Dạ, Khách sạn Vienie hiện đang tuyển dụng vị trí Nhân viên Lễ tân (7.5 - 10 triệu/tháng) và Nhân viên Buồng phòng (6.5 - 8.5 triệu/tháng). Anh/chị có thể kéo xuống mục 'Tuyển dụng' ngay trên Trang chủ và bấm nút 'Ứng tuyển' để nộp hồ sơ trực tuyến nhé!";
    }

    // 11. Ăn sáng / Đồ uống
    if (/(ăn\s*sáng|điểm\s*tâm|nước|cà\s*phê|uống|buffet|đồ\s*ăn)/i.test(msg)) {
        return "Dạ, khách sạn có phục vụ điểm tâm sáng / buffet sáng (100.000đ/phần), nước ngọt (30.000đ), cà phê và nước giải khát tại sảnh hoặc phục vụ tận phòng theo yêu cầu của anh/chị ạ!";
    }

    // 12. Các câu hỏi vu vơ / đời thường / giao tiếp tự nhiên
    if (/(thú\s*cưng|chó|mèo|pet)/i.test(msg)) {
        return "Dạ, để đảm bảo vệ sinh và sự yên tĩnh chung cho các khách lưu trú, hiện khách sạn hạn chế mang thú cưng vào phòng nghỉ ạ. Anh/chị có thể liên hệ trước với lễ tân qua số 0914 161 843 để được tư vấn phương án hỗ trợ tốt nhất nhé!";
    }
    if (/(hút\s*thuốc|thuốc\s*lá)/i.test(msg)) {
        return "Dạ, toàn bộ phòng nghỉ của Khách sạn Vienie đều là phòng không khói thuốc để giữ không khí trong lành. Tuy nhiên khách sạn có khu vực ban công và sân thoáng bên ngoài dành riêng nếu anh/chị có nhu cầu ạ!";
    }
    if (/(ăn\s*chơi|tham\s*quan|gần\s*đây|quanh\s*đây|đi\s*chơi|địa\s*điểm)/i.test(msg)) {
        return "Dạ, xung quanh Khách sạn Vienie có rất nhiều quán cà phê đẹp, khu ẩm thực đêm và các điểm vui chơi trung tâm chỉ cách vài phút di chuyển ạ. Khi nhận phòng, lễ tân sẽ gửi anh/chị bản đồ gợi ý các quán ngon chuẩn vị địa phương nhé!";
    }
    if (/(bớt\s*không|mặc\s*cả|đắt\s*thế|rẻ\s*hơn)/i.test(msg)) {
        return "Dạ, mức giá của Khách sạn Vienie đã được tối ưu rất cạnh tranh kèm đầy đủ tiện nghi miễn phí rồi ạ! Đặc biệt anh/chị có thể dùng thêm mã Voucher giảm giá hoặc chọn các phòng đang có ưu đãi tự động từ AI để tiết kiệm thêm chi phí nhé!";
    }
    if (/(tên\s*gì|là\s*ai|bot\s*hả|người\s*hay\s*máy|mấy\s*tuổi|ăn\s*cơm\s*chưa|buồn\s*quá|trời\s*đẹp)/i.test(msg)) {
        return "Dạ, em là Lễ tân ảo AI của Khách sạn Vienie, luôn tràn đầy năng lượng trực 24/7 để trò chuyện và hỗ trợ anh/chị tìm phòng ưng ý, săn mã Voucher giảm giá và giải đáp mọi thắc mắc đó ạ!";
    }
    if (/^(xin\s*chào|chào|hello|hi|alo|ơi|chào\s*em|chào\s*shop|ê)[\s!?.]*$/i.test(msg)) {
        return "Dạ, em chào anh/chị ạ! Em là Lễ tân ảo của Khách sạn Vienie. Anh/chị đang muốn tìm phòng, hỏi về mã giảm giá Voucher, tiền cọc 30% hay tiện ích phòng nghỉ cứ nhắn em nhé!";
    }
    if (/^(cảm\s*ơn|thank|thanks|cám\s*ơn|tuyệt|ok|oke|hay\s*quá|giỏi)[\s!?.]*$/i.test(msg)) {
        return "Dạ không có gì đâu ạ! Được hỗ trợ anh/chị là niềm vui của em. Cần thêm thông tin gì anh/chị cứ nhắn em bất cứ lúc nào nhé!";
    }

    return null; // Không khớp trực tiếp -> chuyển sang gọi Gemini AI
}

// ==========================================
// 5. SERVER KHỞI CHẠY LẮNG NGHE YÊU CẦU
// ==========================================
const server = http.createServer(async (req, res) => {
    if (req.method !== 'POST' || req.url !== '/chat' || (req.socket.remoteAddress !== '127.0.0.1' && req.socket.remoteAddress !== '::ffff:127.0.0.1' && req.socket.remoteAddress !== '::1')) {
        res.writeHead(403); return res.end();
    }
    if (req.headers['x-chatbot-key'] !== CHATBOT_KEY) { res.writeHead(401); return res.end(); }

    let body = '';
    req.on('data', chunk => body += chunk);
    req.on('end', async () => {
        try {
            const { message, sessionId, userId, firstName } = JSON.parse(body);
            const turns = getSessionHistory(sessionId);

            // 1. Lấy dữ liệu THỰC TẾ từ C# (Chỉ lấy Voucher & Hồ sơ khi khách ĐÃ ĐĂNG NHẬP để tránh lộ mã)
            const [roomsData, vouchersData, profileData] = await Promise.all([
                fetchApi('/api/chatbot/get-dynamic-rooms'),
                userId ? fetchApi('/api/chatbot/vouchers', { userId }) : Promise.resolve([]),
                userId ? fetchApi('/api/chatbot/profile', { userId }) : Promise.resolve(null)
            ]);

            const rawRooms = Array.isArray(roomsData?.result) ? roomsData.result : (Array.isArray(roomsData) ? roomsData : []);
            const liveRooms = rawRooms
                .filter(r => (r.availableCount ?? 1) > 0)
                .map(r => mapDynamicRoomToCard(r, "Phù hợp yêu cầu"));

            const liveVouchers = Array.isArray(vouchersData?.result) ? vouchersData.result : (Array.isArray(vouchersData) ? vouchersData : []);

            // 2. Phân tích ý định của câu hỏi để quyết định có đính kèm thẻ phòng (Room Cards) hay không
            const msgLower = message.toLowerCase();
            const asksAboutVoucher = /(voucher|mã\s*giảm|code|phiếu\s*giảm|mã\s*khuyến\s*mãi)/i.test(msgLower);
            const asksIncreasedRooms = /(tăng\s*giá|lên\s*giá|đắt\s*lên|phòng.*tăng)/i.test(msgLower);
            const asksDiscountRooms = !asksAboutVoucher && /(phòng.*giảm\s*giá|phòng.*khuyến\s*mãi|phòng.*ưu\s*đãi|đang\s*giảm|sale|hạ\s*giá|ưu\s*đãi\s*gì)/i.test(msgLower);
            const asksHotRoom = /(hot\s*nhất|bán\s*chạy|đặt\s*nhiều|phổ\s*biến|ưa\s*chuộng|nổi\s*bật)/i.test(msgLower);
            const asksCheapestRoom = /(rẻ\s*nhất|thấp\s*nhất|tiết\s*kiệm|bình\s*dân)/i.test(msgLower);
            const asksLuxuryRoom = /(đắt\s*nhất|xịn\s*nhất|sang\s*nhất|cao\s*cấp\s*nhất)/i.test(msgLower);
            const isInfoOrCasualQuestion = /(voucher|mã\s*giảm|code|mấy\s*phòng|bao\s*nhiêu\s*phòng|tối\s*đa|dịch\s*vụ|tiện\s*ích|tiện\s*nghi|trang\s*bị|nội\s*thất|khăn|kem|đánh\s*răng|sấy|dầu\s*gội|sữa\s*tắm|bồn\s*tắm|mấy\s*giờ|check\s*in|check\s*out|cọc|30%|hủy|đổi|tuyển\s*dụng|hotline|liên\s*hệ|wifi|bãi\s*xe|giữ\s*xe|ô\s*tô|xe\s*máy|ăn\s*sáng|thú\s*cưng|chó|mèo|hút\s*thuốc)/i.test(msgLower);
            const wantsRoomCards = asksIncreasedRooms || asksDiscountRooms || asksHotRoom || asksCheapestRoom || asksLuxuryRoom || (!isInfoOrCasualQuestion && /(tìm\s*phòng|gợi\s*ý\s*phòng|xem\s*phòng|thuê\s*phòng|đặt\s*phòng\s*nào|phòng.*trống|còn\s*phòng|phòng\s*cho\s*\d|danh\s*sách\s*phòng)/i.test(msgLower));

            let botText = "";
            let collectedCards = [];

            // 3. Kiểm tra trả lời siêu tốc từ dữ liệu SQL thực tế (< 20ms)
            botText = tryDirectHotelAnswer(message, liveRooms, liveVouchers, userId) || "";

            // Đính kèm thẻ phòng tương ứng (Phòng tăng giá / Phòng giảm giá / Hot / Rẻ / Xịn / Tất cả phòng trống)
            if (wantsRoomCards && liveRooms.length > 0) {
                if (asksIncreasedRooms) {
                    collectedCards = liveRooms.filter(r => r.priceChangePercent > 0 || r.pricePerNight > r.originalPrice);
                } else if (asksDiscountRooms) {
                    collectedCards = liveRooms.filter(r => r.priceChangePercent < 0 || r.pricePerNight < r.originalPrice);
                    if (!botText) {
                        botText = collectedCards.length > 0
                            ? "Dạ, hiện tại khách sạn đang áp dụng ưu đãi giảm giá tự động cho các hạng phòng bên dưới, anh/chị xem chi tiết mức giảm ở thẻ phòng nhé!"
                            : "Dạ, hiện tại chưa có hạng phòng nào đang trong khung giờ giảm giá tự động, nhưng anh/chị có thể áp dụng mã Voucher khi đặt phòng nhé!";
                    }
                } else if (asksHotRoom) {
                    const hotRoom = liveRooms.find(r => /deluxe/i.test(r.roomType)) || liveRooms.find(r => r.priceChangePercent > 0) || liveRooms[0];
                    collectedCards = hotRoom ? [hotRoom] : [...liveRooms];
                } else if (asksCheapestRoom) {
                    const cheapest = [...liveRooms].sort((a, b) => a.pricePerNight - b.pricePerNight)[0];
                    collectedCards = cheapest ? [cheapest] : [...liveRooms];
                } else if (asksLuxuryRoom) {
                    const luxury = [...liveRooms].sort((a, b) => b.pricePerNight - a.pricePerNight)[0];
                    collectedCards = luxury ? [luxury] : [...liveRooms];
                } else {
                    collectedCards = [...liveRooms];
                    if (!botText) {
                        botText = "Dạ, em tìm thấy các hạng phòng hiện đang còn trống phù hợp với yêu cầu của anh/chị, anh/chị xem chi tiết ở các thẻ bên dưới nhé!";
                    }
                }
            }

            // 4. Nếu là câu hỏi mở / phức tạp / hỏi tự do bất kỳ -> Gọi trực tiếp Trí tuệ nhân tạo Gemini 3.8 Flash
            if (!botText) {
                const now = new Date();
                const liveRoomsSummary = liveRooms.map(r => {
                    const priceNote = r.priceChangePercent > 0
                        ? `ĐANG TĂNG GIÁ +${r.priceChangePercent}% so với giá gốc ${formatVnd(r.originalPrice)} (Lý do: Nhu cầu đặt cao / sắp hết phòng)`
                        : (r.priceChangePercent < 0 ? `ĐANG GIẢM GIÁ ${r.priceChangePercent}% so với giá gốc ${formatVnd(r.originalPrice)} (Ưu đãi kích cầu AI)` : 'Giữ nguyên giá gốc');
                    return `- Phòng "${r.roomType}": Giá hiện tại ${formatVnd(r.pricePerNight)}/đêm (${priceNote}), Tiền cọc 30% = ${formatVnd(Math.round(r.pricePerNight * 0.3))}/đêm (70% còn lại = ${formatVnd(r.pricePerNight - Math.round(r.pricePerNight * 0.3))}/đêm trả tại quầy), Còn trống: ${r.availableCount} phòng.`;
                }).join('\n');

                const activeVouchers = userId
                    ? liveVouchers.filter(v => (v.isActive ?? true) && (!v.expiryDate || new Date(v.expiryDate) >= now) && ((v.usageLimit ?? 1) > (v.usedCount ?? 0)) && !/^(SECRET|INTERNAL|PRIVATE|ADMIN)/i.test(v.code || ''))
                    : [];
                const liveVouchersSummary = !userId
                    ? '- Khách CHƯA đăng nhập: Tuyệt đối KHÔNG tiết lộ mã Voucher, hãy mời khách Đăng nhập để kiểm tra quyền lợi Voucher riêng của tài khoản.'
                    : (activeVouchers.length > 0
                        ? activeVouchers.map(v => `- Mã "${v.code}": Giảm ${v.discountPercent}% (tối đa ${formatVnd(v.maxDiscountAmount)})`).join('\n')
                        : '- Chưa có mã Voucher rời khả dụng cho tài khoản này.');

                const recentHistory = turns.slice(-6).map(t => `${t.role === 'user' ? 'Khách' : 'Lễ tân AI'}: ${t.text.replace(/<[^>]+>/g, ' ')}`).join('\n');

                const fullPrompt = `Bạn là Lễ tân ảo AI thông minh của Khách sạn Vienie. Hãy trả lời ĐÚNG TRỌNG TÂM, thông minh, tự nhiên, lịch sự (xưng "em", gọi "anh/chị") cho bất kỳ câu hỏi nào của khách.
- Dùng thẻ <b>...</b> để in đậm các thông tin quan trọng (tên phòng, giá tiền, số liệu), KHÔNG dùng dấu sao **.
- Dữ liệu phòng & giá động AI thời gian thực từ SQL Server:
${liveRoomsSummary}
- Tiện nghi miễn phí có sẵn trong phòng:
  + Tất cả các phòng (Standard, Deluxe, Suite, VIP): Khăn tắm sạch thay mới mỗi ngày, bộ kem đánh răng & bàn chải, dầu gội, sữa tắm, máy lạnh, TV, ấm siêu tốc, nước nóng lạnh, WiFi tốc độ cao, 2 chai nước suối miễn phí/ngày, bãi đỗ xe ô tô & xe máy miễn phí có bảo vệ 24/24.
  + Riêng phòng VIP & Suite có thêm: Bồn tắm nằm thư giãn cao cấp, áo choàng tắm, máy sấy tóc, bàn làm việc lớn, minibar, trà & cà phê miễn phí.
  + Dịch vụ phụ thu tùy chọn khi đặt phòng: Khăn tắm thêm (+20.000đ), Kem đánh răng thêm (+15.000đ), Nước ngọt (+30.000đ), Bữa sáng tại phòng / Buffet sáng (+100.000đ).
- Dữ liệu Voucher hiện tại:
${liveVouchersSummary}
- Quy định & thông tin khách sạn:
${hotelKnowledgeText}
${recentHistory ? `\nLịch sử trò chuyện gần đây:\n${recentHistory}\n` : ''}
Khách hỏi: "${message}"
Trả lời trực tiếp vào trọng tâm câu hỏi của khách:`;

                try {
                    const result = await withTimeout(chatModel.generateContent(fullPrompt), 25000);
                    if (result && result.response) {
                        botText = result.response.text().trim();
                    }
                } catch (llmErr) {
                    console.error(`[LỖI GEMINI SDK - ${PRIMARY_MODEL}]:`, llmErr.message);
                }
            }

            // 5. Fallback cuối cùng nếu Google Gemini 503
            if (!botText) {
                if (liveRooms && liveRooms.length > 0) {
                    const roomSummary = liveRooms.map(r => `${r.roomType} (${formatVnd(r.pricePerNight)}/đêm)`).join(', ');
                    botText = `Dạ, về câu hỏi của anh/chị, tại Khách sạn Vienie bên em luôn sẵn sàng hỗ trợ linh hoạt theo nhu cầu của khách lưu trú ạ. Hiện khách sạn đang có các hạng phòng trống: ${roomSummary}. Anh/chị cần hỗ trợ chi tiết hơn cứ nhắn em hoặc liên hệ lễ tân 24/7 qua số 0914 161 843 nhé!`;
                } else {
                    botText = "Dạ, em luôn sẵn sàng hỗ trợ anh/chị về phòng nghỉ, giá phòng, mã Voucher giảm giá và các tiện ích tại Khách sạn Vienie ạ!";
                }
            }

            // Định dạng HTML gọn đẹp (chuyển **in đậm** -> <b>, *nghiêng* -> <i>, xuống dòng -> <br>) để không lộ dấu *
            const cleanHtmlReply = (botText || "")
                .replace(/\*\*(.+?)\*\*/g, "<b>$1</b>")
                .replace(/\*(.+?)\*/g, "<i>$1</i>")
                .replace(/\n/g, "<br>");

            turns.push({ role: "user", text: message });
            turns.push({ role: "model", text: cleanHtmlReply });
            if (turns.length > 20) {
                turns.splice(0, turns.length - 20);
            }

            res.writeHead(200, { 'Content-Type': 'application/json; charset=utf-8' });
            res.end(JSON.stringify({ reply: cleanHtmlReply, cards: collectedCards }));
        } catch (err) {
            console.error("Lỗi xử lý chatbot:", err);
            res.writeHead(500, { 'Content-Type': 'application/json; charset=utf-8' });
            res.end(JSON.stringify({ reply: "Xin lỗi, đã có lỗi xử lý.", cards: [] }));
        }
    });
});

server.listen(3000, '127.0.0.1', () => {
    console.log('[Chatbot AI] Chatbot Service Running (127.0.0.1:3000) với Model:', PRIMARY_MODEL);
    loadKnowledgeLocal();
});
