using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Features.Admin;
using ShopHub.Domain.Content;
using ShopHub.Domain.SystemConfig;
using ShopHub.Infrastructure.Persistence;

namespace ShopHub.Infrastructure.Seed;

/// <summary>
/// Reference content (always, like the carriers): legal pages, help articles and the editable message templates.
/// Each part checks its own rows; admins edit them afterwards (VI.8) and re-runs never overwrite an edit.
/// </summary>
public sealed class ContentSeeder(ShopHubDbContext db, IClock clock, ILogger<ContentSeeder> logger)
{
    private sealed record Page(CmsKind Kind, string Slug, string Title, string? Topic, int Order, string Html);

    private sealed record PostSeed(PostKind Kind, string Slug, string Title, string? Summary, string? Category, string[] Tags, bool Featured, bool Banner,
        int Order, string Html);

    private static readonly PostSeed[] Posts =
    [
        new(PostKind.News, "khai-mac-cho-tet-cong-doan-2027", "Khai mạc Chợ Tết Công đoàn năm 2027 trực tuyến",
            "Chương trình dành cho đoàn viên, người lao động trên cả nước với hàng nghìn sản phẩm Tết giá ưu đãi và phiếu quà tặng Công đoàn.",
            "Tin chương trình", ["chợ tết", "công đoàn"], true, true, 1, """
            <p>Chợ Tết Công đoàn năm 2027 trực tuyến chính thức mở cửa, kết nối đoàn viên, người lao động với các doanh nghiệp cung ứng hàng hoá Tết chất lượng, giá ưu đãi.</p>
            <h2>Đối tượng tham gia</h2>
            <p>Đoàn viên công đoàn, người lao động và cán bộ công đoàn các cấp. Đoàn viên được nhận phiếu quà tặng điện tử theo đợt phát hành của Tổng Liên đoàn.</p>
            <h2>Cách tham gia</h2>
            <ol><li>Kích hoạt tài khoản bằng số điện thoại đã đăng ký với công đoàn cơ sở.</li><li>Chọn sản phẩm, thêm vào giỏ hàng.</li><li>Thanh toán bằng phiếu quà tặng (xác thực OTP) hoặc COD.</li></ol>
            """),
        new(PostKind.News, "huong-dan-dung-phieu-qua-tang-cong-doan", "Hướng dẫn sử dụng phiếu quà tặng Công đoàn",
            "Phiếu quà tặng điện tử được lưu trong Kho voucher của đoàn viên; khi thanh toán cần xác thực mã OTP gửi về số điện thoại.",
            "Hướng dẫn", ["phiếu quà tặng", "voucher"], true, false, 2, """
            <p>Phiếu quà tặng Công đoàn là voucher điện tử do Tổng Liên đoàn phát hành cho đoàn viên. Phiếu được dùng tại các cửa hàng tham gia chương trình.</p>
            <ul><li>Xem phiếu trong mục <strong>Tài khoản → Kho voucher</strong>.</li><li>Khi đặt hàng, chọn phiếu ở bước thanh toán, nhập mã OTP gửi tới số điện thoại của chủ phiếu.</li><li>Huỷ đơn hoặc trả hàng: giá trị phiếu được hoàn lại theo quy định.</li></ul>
            """),
        new(PostKind.ProductArticle, "goi-y-gio-qua-tet-hang-viet", "Gợi ý giỏ quà Tết hàng Việt cho gia đình",
            "Bánh kẹo, đặc sản vùng miền, đồ gia dụng thiết yếu — những lựa chọn hàng Việt Nam chất lượng cho mùa Tết.",
            "Bài viết hàng hoá", ["hàng việt nam", "quà tết"], false, false, 3, """
            <p>Ưu tiên dùng hàng Việt Nam là tiêu chí của Chợ Tết Công đoàn. Dưới đây là một số gợi ý giỏ quà phù hợp nhiều mức chi tiêu.</p>
            <h2>Giỏ quà truyền thống</h2><p>Bánh chưng, mứt Tết, trà, hạt dinh dưỡng của các cơ sở sản xuất trong nước.</p>
            <h2>Giỏ quà thiết thực</h2><p>Dầu ăn, nước mắm, gạo đặc sản, đồ gia dụng nhỏ — dùng được lâu sau Tết.</p>
            """),
        new(PostKind.Footer, "gioi-thieu-chuong-trinh", "Giới thiệu chương trình", null, null, [], false, false, 1, """
            <p>Chợ Tết Công đoàn trực tuyến là chương trình của Tổng Liên đoàn Lao động Việt Nam nhằm chăm lo Tết cho đoàn viên, người lao động, đồng thời hỗ trợ doanh nghiệp tiêu thụ hàng Việt Nam.</p>
            """),
        new(PostKind.Footer, "thong-tin-tuyen-dung", "Thông tin tuyển dụng", null, null, [], false, false, 2, """
            <p>Ban Tổ chức tuyển cộng tác viên hỗ trợ khách hàng (CSKH) trong thời gian cao điểm Tết. Ứng viên gửi hồ sơ qua email hỗ trợ ghi ở chân trang.</p>
            """),
    ];

    public async Task SeedAsync(CancellationToken ct)
    {
        var now = clock.UtcNow;
        var existing = await db.CmsPages.Select(p => p.Slug).ToListAsync(ct);
        var pages = Pages.Where(p => !existing.Contains(p.Slug)).ToList();
        foreach (var p in pages) db.CmsPages.Add(new CmsPage(p.Kind, p.Slug, p.Title, p.Html, p.Topic, p.Order, true, now));

        var templates = await db.MessageTemplates.Select(t => new { t.Key, t.Channel }).ToListAsync(ct);
        var missing = TemplateCatalog.All.Where(d => !templates.Any(t => t.Key == d.Key && t.Channel == d.Channel)).ToList();
        foreach (var d in missing) db.MessageTemplates.Add(new MessageTemplate(d.Key, d.Channel, d.Name, d.Subject, d.Body, d.Placeholders, now));

        // Bản tin (UC17–UC19, UC36–UC38): a few platform posts so the news pages, the home block and the footer are not empty
        var postSlugs = await db.Posts.IgnoreQueryFilters().Select(p => p.Slug).ToListAsync(ct);
        var posts = Posts.Where(p => !postSlugs.Contains(p.Slug)).ToList();
        for (var i = 0; i < posts.Count; i++)
        {
            var d = posts[i];
            var post = new Post(null, d.Kind, d.Slug);
            post.Edit(d.Title, null, d.Summary, d.Html, "Ban Tổ chức Chợ Tết Công đoàn", d.Category, d.Tags, [], null, null, d.Kind != PostKind.Footer, d.Order);
            post.SetStatus(PostStatus.Published, now.AddDays(-posts.Count + i), now);
            post.Flag(d.Featured, d.Banner);
            db.Posts.Add(post);
        }

        if (pages.Count + missing.Count + posts.Count == 0) return;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seeded {Pages} content page(s), {Templates} message template(s) and {Posts} post(s)", pages.Count, missing.Count, posts.Count);
    }

    private static readonly Page[] Pages =
    [
        new(CmsKind.Page, "dieu-khoan-su-dung", "Điều khoản sử dụng", null, 1, """
            <h2>1. Phạm vi áp dụng</h2>
            <p>Điều khoản này áp dụng cho mọi người dùng truy cập và sử dụng sàn thương mại điện tử Chợ Tết Công đoàn, bao gồm người mua, người bán và khách vãng lai. Khi đăng ký tài khoản hoặc đặt hàng, bạn đồng ý tuân thủ Điều khoản sử dụng, Quy chế hoạt động và Chính sách bảo mật của sàn.</p>
            <h2>2. Tài khoản</h2>
            <p>Bạn chịu trách nhiệm về tính chính xác của thông tin đăng ký và bảo mật mật khẩu, mã OTP. Không chia sẻ mã OTP cho bất kỳ ai, kể cả người tự xưng là nhân viên Chợ Tết Công đoàn. Sàn có quyền tạm khoá tài khoản có dấu hiệu gian lận, lạm dụng khuyến mãi hoặc vi phạm pháp luật.</p>
            <h2>3. Giao dịch</h2>
            <p>Hợp đồng mua bán được lập giữa người mua và người bán; Chợ Tết Công đoàn là đơn vị cung cấp nền tảng, giữ tiền thanh toán của người mua cho tới khi đơn hoàn thành rồi mới thanh toán cho người bán. Giá, phí vận chuyển và giảm giá hiển thị tại bước thanh toán là giá cuối cùng người mua phải trả.</p>
            <h2>4. Nội dung do người dùng đăng</h2>
            <p>Người dùng không được đăng nội dung vi phạm pháp luật, hàng giả, hàng cấm, nội dung xúc phạm hoặc thông tin liên hệ nhằm giao dịch ngoài sàn. Sàn có quyền ẩn, gỡ nội dung và ghi điểm phạt đối với người bán vi phạm.</p>
            <h2>5. Giới hạn trách nhiệm</h2>
            <p>Chợ Tết Công đoàn không chịu trách nhiệm đối với giao dịch thực hiện ngoài nền tảng. Mọi khiếu nại liên quan tới đơn hàng trên sàn được giải quyết theo Chính sách trả hàng & hoàn tiền.</p>
            <h2>6. Sửa đổi</h2>
            <p>Điều khoản có thể được cập nhật; phiên bản mới có hiệu lực kể từ khi đăng trên trang này.</p>
            """),
        new(CmsKind.Page, "quy-che-hoat-dong", "Quy chế hoạt động sàn", null, 2, """
            <h2>1. Nguyên tắc chung</h2>
            <p>Chợ Tết Công đoàn hoạt động theo mô hình sàn giao dịch thương mại điện tử theo Nghị định 52/2013/NĐ-CP và Nghị định 85/2021/NĐ-CP. Người bán được xác minh danh tính (CCCD hoặc giấy phép kinh doanh) trước khi bán hàng.</p>
            <h2>2. Quy trình giao dịch</h2>
            <ol><li>Người mua chọn sản phẩm, đặt hàng và thanh toán (COD, ví điện tử, thẻ, Ví Chợ Tết).</li><li>Người bán xác nhận, đóng gói và giao cho đơn vị vận chuyển.</li><li>Người mua nhận hàng, bấm "Đã nhận được hàng" hoặc đơn tự hoàn thành sau thời hạn quy định.</li><li>Sàn giải ngân cho người bán sau khi trừ phí theo biểu phí công bố.</li></ol>
            <h2>3. Điểm phạt người bán</h2>
            <p>Người bán giao hàng trễ, huỷ đơn không lý do chính đáng, đăng hàng vi phạm sẽ bị ghi điểm phạt. Điểm phạt có thời hạn; vượt ngưỡng sẽ bị hạn chế hiển thị, cấm tham gia chiến dịch hoặc khoá shop.</p>
            <h2>4. Giải quyết tranh chấp</h2>
            <p>Tranh chấp giữa người mua và người bán được giải quyết trước hết qua thương lượng; nếu không đạt thoả thuận, người mua gửi khiếu nại lên sàn, sàn xem xét bằng chứng của hai bên và ra quyết định cuối cùng.</p>
            <h2>5. Bảo vệ người tiêu dùng</h2>
            <p>Tiền của người mua được sàn giữ hộ cho tới khi đơn hoàn thành; mọi yêu cầu hoàn tiền hợp lệ được hoàn về đúng nguồn thanh toán.</p>
            """),
        new(CmsKind.Page, "chinh-sach-bao-mat", "Chính sách bảo mật & xử lý dữ liệu cá nhân", null, 3, """
            <h2>1. Dữ liệu thu thập</h2>
            <p>Chợ Tết Công đoàn thu thập họ tên, số điện thoại, email, địa chỉ nhận hàng, lịch sử mua hàng và thông tin thiết bị đăng nhập để cung cấp dịch vụ. Số tài khoản ngân hàng và số giấy tờ tuỳ thân được mã hoá khi lưu trữ.</p>
            <h2>2. Mục đích xử lý</h2>
            <p>Dữ liệu được dùng để xử lý đơn hàng, giao hàng, thanh toán, hỗ trợ khách hàng, phòng chống gian lận và gửi thông báo theo lựa chọn của bạn (có thể tắt từng loại trong Cài đặt thông báo).</p>
            <h2>3. Chia sẻ dữ liệu</h2>
            <p>Thông tin nhận hàng được chia sẻ cho người bán và đơn vị vận chuyển của đơn đó. Chợ Tết Công đoàn không bán dữ liệu cá nhân cho bên thứ ba.</p>
            <h2>4. Quyền của chủ thể dữ liệu</h2>
            <p>Theo Nghị định 13/2023/NĐ-CP, bạn có quyền được biết, đồng ý, truy cập, chỉnh sửa, yêu cầu xoá dữ liệu và rút lại sự đồng ý. Bạn có thể tải dữ liệu của mình hoặc yêu cầu xoá tài khoản trong mục Tài khoản.</p>
            <h2>5. Lưu trữ</h2>
            <p>Dữ liệu đơn hàng được lưu theo thời hạn kế toán bắt buộc; khi xoá tài khoản, thông tin cá nhân được ẩn danh hoá.</p>
            """),
        new(CmsKind.Page, "chinh-sach-tra-hang", "Chính sách trả hàng & hoàn tiền", null, 4, """
            <h2>1. Thời hạn</h2>
            <p>Người mua có thể yêu cầu trả hàng / hoàn tiền trong vòng 15 ngày kể từ khi đơn được giao thành công.</p>
            <h2>2. Trường hợp áp dụng</h2>
            <ul><li>Thiếu hàng, sai hàng, hàng hư hỏng.</li><li>Hàng không giống mô tả.</li><li>Hàng giả, hàng nhái.</li></ul>
            <h2>3. Quy trình</h2>
            <p>Chọn sản phẩm và số lượng, lý do, ảnh / video bằng chứng và hình thức Chỉ hoàn tiền hoặc Trả hàng & hoàn tiền. Người bán phản hồi trong thời hạn quy định; nếu người bán từ chối, người mua có thể khiếu nại để sàn phân xử.</p>
            <h2>4. Số tiền hoàn</h2>
            <p>Số tiền hoàn là phần người mua thực trả cho các sản phẩm trả lại sau khi đã trừ giảm giá; hoàn về đúng nguồn: thanh toán online hoàn qua cổng, COD và Ví Chợ Tết hoàn vào Ví Chợ Tết, xu đã dùng được trả lại.</p>
            """),
        new(CmsKind.Page, "huong-dan-mua-hang", "Hướng dẫn mua hàng", null, 5, """
            <ol><li>Tìm sản phẩm bằng ô tìm kiếm (gõ không dấu vẫn ra) hoặc theo danh mục.</li><li>Chọn phân loại, số lượng rồi bấm "Thêm vào giỏ hàng" hoặc "Mua ngay".</li><li>Trong giỏ, tick các sản phẩm muốn mua; mỗi shop là một đơn riêng.</li><li>Ở trang thanh toán, chọn địa chỉ, đơn vị vận chuyển, voucher, Xu Chợ Tết và phương thức thanh toán.</li><li>Theo dõi đơn tại Tài khoản → Đơn mua; bấm "Đã nhận được hàng" khi nhận đủ hàng.</li></ol>
            """),
        // UC55 (Phase 15 A2): the payment, warranty and seller guide pages — text follows the rules the code applies
        // (CheckoutBuilder, GiftCore, OrderLifecycle, ReturnFeatures, Product.Warranty*, ShopFeatures, TetPriceFeatures,
        // GiftSettlement). Parameter values are quoted as "theo cấu hình" because admins can change them.
        new(CmsKind.Page, "chinh-sach-thanh-toan", "Chính sách thanh toán", null, 6, $"""
            <h2>1. Phương thức thanh toán</h2>
            <p>Ở bước thanh toán, mỗi đơn (mỗi shop một đơn) chọn một phương thức. Phương thức nào không dùng được cho đơn đó sẽ hiện kèm lý do.</p>
            <ul>
            <li><strong>Phiếu quà tặng Công đoàn</strong> — phiếu điện tử do Tổng Liên đoàn phát hành cho đoàn viên, lưu trong Tài khoản → Kho voucher.</li>
            <li><strong>Thanh toán khi nhận hàng (COD)</strong> — áp dụng cho đơn có giá trị tới mức tối đa Ban tổ chức cấu hình (mặc định 20.000.000 ₫) và đơn vị vận chuyển có thu hộ.</li>
            <li><strong>Ví Chợ Tết</strong> — cần kích hoạt ví, số dư đủ cho đơn và nhập mật khẩu ví 6 số.</li>
            <li><strong>Cổng thanh toán trực tuyến</strong> (VNPay, MoMo, ZaloPay — thẻ nội địa, thẻ quốc tế, mã QR ngân hàng) — chỉ hiện khi Ban tổ chức đã bật cổng đó. Đơn thanh toán trực tuyến chưa trả tiền sẽ tự huỷ sau thời hạn cấu hình (mặc định 15 phút); hàng, voucher và xu được trả lại.</li>
            </ul>
            <h2>2. Thanh toán bằng phiếu quà tặng Công đoàn</h2>
            <ol>
            <li>Chọn phương thức "Phiếu quà tặng Công đoàn"; hệ thống tự chọn các phiếu dùng được cho shop của đơn, ưu tiên phiếu sắp hết hạn và phiếu chỉ dùng ở ít shop.</li>
            <li>Bấm gửi mã: mã <strong>OTP 6 số</strong> được gửi qua SMS tới số điện thoại của <strong>chủ phiếu</strong>. Mã có hiệu lực 5 phút, nhập sai tối đa 5 lần; số lần gửi lại mã mỗi giờ / mỗi ngày bị giới hạn.</li>
            <li>Nhập đúng mã OTP rồi bấm Đặt hàng — số dư phiếu chỉ bị trừ khi đơn được tạo thành công.</li>
            </ol>
            <ul>
            <li>Phiếu chỉ dùng tại các cửa hàng nằm trong phạm vi của đợt phát hành, trong thời gian hiệu lực của đợt.</li>
            <li>Tổng giá trị các phiếu đã chọn phải đủ trả <strong>toàn bộ</strong> đơn; phần thiếu không trả thêm bằng COD hay phương thức khác — hãy chọn thêm phiếu hoặc bớt sản phẩm.</li>
            <li>Đơn dùng phiếu quà tặng không áp dụng cùng mã giảm giá của sàn; voucher của shop vẫn dùng được.</li>
            <li>Tuỳ đợt phát hành, phiếu dùng nhiều lần tới khi hết số dư hoặc chỉ dùng một lần (phần dư không được giữ lại).</li>
            <li><strong>Mua hộ / nhận hộ:</strong> cán bộ công đoàn cơ sở đặt hộ đoàn viên thuộc đơn vị mình quản lý; mã OTP gửi tới số điện thoại của <strong>chính đoàn viên</strong> để đồng ý, người đặt hộ được ghi trong đơn.</li>
            <li>Không chia sẻ mã OTP cho bất kỳ ai, kể cả người tự xưng là nhân viên Chợ Tết Công đoàn.</li>
            </ul>
            <h2>3. Hoàn tiền khi huỷ đơn hoặc trả hàng</h2>
            <ul>
            <li><strong>Phiếu quà tặng:</strong> giá trị đã trả được hoàn ngay về đúng các phiếu đã dùng (không vượt mệnh giá phiếu). Phiếu đã hết hạn được gia hạn thêm một số ngày theo cấu hình (mặc định 7 ngày) để dùng phần được hoàn. Phiếu đã bị thu hồi thì không được hoàn.</li>
            <li><strong>Ví Chợ Tết:</strong> hoàn về Ví Chợ Tết.</li>
            <li><strong>Cổng thanh toán trực tuyến:</strong> hoàn qua cổng đã thanh toán.</li>
            <li><strong>COD:</strong> đơn huỷ trước khi giao không phát sinh khoản thu; tiền của hàng trả lại sau khi đã nhận được hoàn vào Ví Chợ Tết.</li>
            <li>Xu Chợ Tết đã dùng được trả lại dưới dạng xu.</li>
            </ul>
            <p>Điều kiện và thời hạn trả hàng xem tại Chính sách trả hàng &amp; hoàn tiền.</p>
            {CmsDemoNote.Html}
            """),
        new(CmsKind.Page, "chinh-sach-bao-hanh", "Chính sách bảo hành", null, 7, $"""
            <h2>1. Ai bảo hành</h2>
            <p>Sản phẩm trên Chợ Tết Công đoàn được bảo hành theo chính sách của <strong>nhà bán hàng</strong> (hoặc của nhà sản xuất do nhà bán hàng công bố). Chợ Tết Công đoàn là nền tảng kết nối, không trực tiếp bảo hành sản phẩm, nhưng hỗ trợ người mua liên hệ nhà bán và giải quyết khiếu nại.</p>
            <h2>2. Thời hạn bảo hành</h2>
            <ul>
            <li>Nhà bán hàng khai thời hạn bảo hành (số tháng, tối đa 120 tháng) và ghi chú chính sách bảo hành cho từng sản phẩm.</li>
            <li>Thông tin này hiển thị ở dòng <strong>"Bảo hành"</strong> trong bảng thông số trên trang chi tiết sản phẩm. Sản phẩm không có dòng này là sản phẩm nhà bán không công bố bảo hành — hãy nhắn tin hỏi shop trước khi mua.</li>
            <li>Thời hạn bảo hành tính từ ngày người mua nhận hàng; giữ lại hoá đơn, phiếu bảo hành (nếu có) và thông tin đơn hàng trên sàn.</li>
            </ul>
            <h2>3. Yêu cầu bảo hành</h2>
            <ol>
            <li>Vào Tài khoản → Đơn mua → chi tiết đơn, bấm <strong>Liên hệ shop</strong> và gửi mô tả lỗi kèm ảnh / video.</li>
            <li>Nhà bán hướng dẫn gửi sản phẩm tới trung tâm bảo hành hoặc xử lý theo chính sách đã công bố.</li>
            <li>Nếu nhà bán không phản hồi hoặc không thực hiện đúng chính sách đã công bố, liên hệ bộ phận chăm sóc khách hàng của Chợ Tết Công đoàn để được hỗ trợ.</li>
            </ol>
            <h2>4. Hàng lỗi khi vừa nhận</h2>
            <p>Hàng thiếu, sai, hư hỏng, không đúng mô tả hoặc hàng giả: thay vì bảo hành, người mua gửi yêu cầu <strong>Trả hàng / Hoàn tiền</strong> trong thời hạn cấu hình (mặc định 15 ngày kể từ khi giao thành công), kèm 1–10 ảnh / video bằng chứng. Nhà bán phản hồi trong thời hạn quy định, quá hạn hệ thống tự chấp thuận. Chi tiết tại Chính sách trả hàng &amp; hoàn tiền.</p>
            {CmsDemoNote.Html}
            """),
        new(CmsKind.Page, "huong-dan-ban-hang", "Hướng dẫn bán hàng", null, 8, $"""
            <h2>1. Đăng ký cửa hàng</h2>
            <ol>
            <li>Đăng nhập, vào <strong>Kênh Người Bán → Đăng ký shop</strong>.</li>
            <li>Khai tên shop, loại shop (cá nhân hoặc doanh nghiệp), mô tả, kho lấy hàng (người liên hệ, số điện thoại, địa chỉ), đơn vị vận chuyển và tài khoản ngân hàng nhận tiền.</li>
            <li>Xác minh: cá nhân khai họ tên và số CCCD 12 số kèm ảnh hai mặt; doanh nghiệp khai tên doanh nghiệp, <strong>mã số thuế</strong> (không trùng với cửa hàng khác) và tệp giấy phép kinh doanh.</li>
            <li>Hồ sơ ở trạng thái <strong>Chờ duyệt</strong>. Ban tổ chức duyệt hoặc từ chối kèm lý do; bị từ chối thì sửa và gửi lại.</li>
            </ol>
            <h2>2. Hồ sơ pháp lý</h2>
            <p>Tại Kênh Người Bán → Hồ sơ pháp lý, tải lên giấy phép kinh doanh, giấy chứng nhận an toàn thực phẩm, giấy chứng nhận nhãn hiệu, giấy uỷ quyền phân phối, công bố chất lượng sản phẩm… Mỗi giấy tờ được duyệt riêng; tải bản mới thì giấy tờ đó chuyển lại <strong>Chờ duyệt</strong>. Giấy tờ đã duyệt không xoá được.</p>
            <h2>3. Đăng sản phẩm</h2>
            <ul>
            <li>Vào Sản phẩm → Thêm sản phẩm: tên, ngành hàng, ảnh / video, mô tả, phân loại (màu, size…), giá bán, giá gốc (không thấp hơn giá bán), tồn kho, cân nặng, thời hạn và ghi chú bảo hành.</li>
            <li>Cờ <strong>Hàng Việt Nam</strong> tự bật khi xuất xứ là Việt Nam (có thể bỏ chọn).</li>
            <li>"Lưu" giữ sản phẩm ở trạng thái Nháp; <strong>"Lưu &amp; gửi duyệt"</strong> chuyển sang Chờ duyệt. Sản phẩm chỉ hiện trên sàn sau khi Ban tổ chức duyệt; sửa tên, ảnh hoặc ngành hàng của sản phẩm đã duyệt có thể phải duyệt lại.</li>
            </ul>
            <h2>4. Giá ưu đãi Chợ Tết</h2>
            <p>Với từng phân loại, nhập <strong>Giá ưu đãi Chợ Tết</strong> — phải thấp hơn giá bán; để trống hoặc 0 là bỏ giá ưu đãi. Giá áp dụng trong thời gian diễn ra chương trình do Ban tổ chức cấu hình. Nếu cùng lúc shop có chương trình giảm giá hoặc Flash Sale rẻ hơn, người mua được giá thấp hơn.</p>
            <h2>5. Xử lý đơn hàng</h2>
            <ol>
            <li>Đơn mới ở tab <strong>Chờ xác nhận</strong>. Bấm Chuẩn bị hàng, chọn khung giờ lấy hàng hoặc tự mang ra bưu cục; đơn chuyển sang Chờ lấy hàng và vận đơn được tạo. Phiếu xuất bán được tự sinh trong sổ kho của shop.</li>
            <li>Chuẩn bị hàng đúng hạn (mặc định 2 ngày làm việc): quá hạn đơn tự huỷ và shop bị ghi điểm phạt.</li>
            <li>Yêu cầu huỷ của người mua cần được phản hồi trong 24 giờ (mặc định), quá hạn hệ thống tự chấp thuận.</li>
            <li>Sau khi giao thành công, đơn tự hoàn thành sau số ngày cấu hình nếu người mua không bấm "Đã nhận được hàng". Yêu cầu trả hàng phải được phản hồi trong thời hạn quy định.</li>
            </ol>
            <h2>6. Đối soát phiếu quà tặng Công đoàn</h2>
            <p>Đơn trả bằng phiếu quà tặng được ghi nhận như đơn đã thanh toán. Tại Kênh Người Bán → Tài chính → tab <strong>Phiếu quà tặng Công đoàn</strong>, shop xem số tiền khách trả bằng phiếu, phần hoàn lại phiếu (huỷ / trả hàng), số thực nhận và số đơn. Ban tổ chức lập <strong>kỳ đối soát</strong> theo khoảng ngày; mỗi kỳ hiện số phải thanh toán cho shop và trạng thái Chờ thanh toán / Đã thanh toán kèm số chứng từ chuyển tiền.</p>
            {CmsDemoNote.Html}
            """),
        // UC55 "quyền riêng tư" (Phase 15): its own page next to chinh-sach-bao-mat (UC54); the text states only what the code does
        // (ConsentRecord + ACCOUNT.PRIVACY_POLICY_VERSION, IdCardCipher / IdCardHash, MaskPhone, UnionScope + gift OTP to the member,
        // typed receiver not saved, [PersonalData] audit, /account/export, account deletion, notification settings)
        new(CmsKind.Page, "chinh-sach-quyen-rieng-tu", "Chính sách quyền riêng tư", null, 9, $"""
            <p>Trang này giải thích cách Chợ Tết Công đoàn tôn trọng quyền riêng tư của đoàn viên, người lao động khi dùng website và ứng dụng di động, theo Nghị định 13/2023/NĐ-CP về bảo vệ dữ liệu cá nhân. Danh sách dữ liệu thu thập, mục đích xử lý và thời hạn lưu trữ xem tại <a href="/trang/chinh-sach-bao-mat">Chính sách bảo mật &amp; xử lý dữ liệu cá nhân</a>.</p>
            <h2>1. Sự đồng ý của bạn</h2>
            <p>Khi đăng ký tài khoản, hoặc kích hoạt tài khoản do công đoàn cơ sở nhập sẵn, bạn đọc và đồng ý chính sách xử lý dữ liệu cá nhân. Hệ thống lưu bản ghi đồng ý gồm phiên bản chính sách, thời điểm, địa chỉ IP và thiết bị. Khi chính sách đổi sang phiên bản mới, ứng dụng hỏi lại sự đồng ý của bạn.</p>
            <h2>2. Dữ liệu nhạy cảm được che và mã hoá</h2>
            <ul>
            <li>Số CCCD được mã hoá trước khi lưu; hệ thống chỉ giữ thêm một mã băm để kiểm tra trùng khi nhập danh sách đoàn viên, không giải mã.</li>
            <li>Số điện thoại được che (ví dụ 0912 *** 678) ở những màn hình không cần số đầy đủ, như khi cán bộ công đoàn tìm đoàn viên để mua hộ.</li>
            <li>Mã OTP không được lưu ở dạng đọc được và không được ghi vào nhật ký.</li>
            </ul>
            <h2>3. Mua hộ, nhận hộ</h2>
            <p>Cán bộ công đoàn cơ sở chỉ tìm được đoàn viên thuộc đơn vị mình quản lý. Muốn dùng phiếu quà tặng của đoàn viên, cán bộ phải nhập mã OTP gửi tới số điện thoại của chính đoàn viên đó. Đơn mua hộ ghi rõ người đặt hộ, và đoàn viên xem được đơn trong mục Đơn mua của mình. Người nhận hộ nhập tay ở bước thanh toán chỉ dùng cho đơn đó, không được lưu vào sổ địa chỉ.</p>
            <h2>4. Ai được xem dữ liệu của bạn</h2>
            <p>Người bán và đơn vị vận chuyển chỉ nhận thông tin cần để giao đơn của họ. Cán bộ vận hành, chăm sóc khách hàng chỉ xem trong phạm vi quyền được giao; mỗi lần xem chi tiết hoặc xuất dữ liệu cá nhân của đoàn viên được ghi vào nhật ký hệ thống (ai, khi nào, từ địa chỉ IP nào, lý do) để Tổng Liên đoàn kiểm tra.</p>
            <h2>5. Quyền của bạn và cách thực hiện</h2>
            <ul>
            <li><strong>Xem, sửa thông tin:</strong> Tài khoản → Hồ sơ, Địa chỉ.</li>
            <li><strong>Tải dữ liệu của tôi:</strong> Tài khoản → Quyền riêng tư → Tải dữ liệu.</li>
            <li><strong>Chọn thông báo nhận:</strong> Tài khoản → Cài đặt thông báo, bật / tắt từng loại.</li>
            <li><strong>Rút lại sự đồng ý, xoá dữ liệu:</strong> yêu cầu xoá tài khoản tại Tài khoản → Quyền riêng tư (trên ứng dụng cần xác thực OTP). Tài khoản còn đơn đang xử lý hoặc còn số dư thì phải hoàn tất trước; sau khi xoá, thông tin cá nhân được ẩn danh hoá, chỉ giữ chứng từ đơn hàng theo thời hạn kế toán bắt buộc.</li>
            </ul>
            <h2>6. Liên hệ</h2>
            <p>Mọi câu hỏi hoặc khiếu nại về dữ liệu cá nhân, vui lòng gửi qua trang Liên hệ hoặc chat với Chăm sóc khách hàng; chúng tôi phản hồi trong thời hạn pháp luật quy định.</p>
            {CmsDemoNote.Html}
            """),
        new(CmsKind.Help, "tro-giup-quen-mat-khau", "Tôi quên mật khẩu, phải làm sao?", "Tài khoản", 1,
            "<p>Tại trang đăng nhập bấm <strong>Quên mật khẩu</strong>, nhập số điện thoại hoặc email đã đăng ký, nhập mã OTP rồi đặt mật khẩu mới. Đổi mật khẩu sẽ đăng xuất mọi thiết bị khác.</p>"),
        new(CmsKind.Help, "tro-giup-xoa-tai-khoan", "Làm sao để xoá tài khoản?", "Tài khoản", 2,
            "<p>Vào Tài khoản → Hồ sơ → Yêu cầu xoá tài khoản. Tài khoản còn đơn chưa hoàn tất hoặc còn số dư Ví Chợ Tết thì chưa xoá được.</p>"),
        new(CmsKind.Help, "tro-giup-huy-don", "Tôi muốn huỷ đơn hàng", "Mua hàng", 1,
            "<p>Đơn đang <strong>Chờ xác nhận</strong> bạn tự huỷ được ngay. Khi shop đã xác nhận, bạn gửi yêu cầu huỷ; shop có 24 giờ để phản hồi, quá hạn hệ thống tự chấp thuận.</p>"),
        new(CmsKind.Help, "tro-giup-voucher", "Vì sao tôi không dùng được voucher?", "Mua hàng", 2,
            "<p>Voucher có điều kiện đơn tối thiểu, thời gian, số lượt và phạm vi áp dụng. Ở màn chọn voucher, mã không dùng được hiển thị kèm lý do, ví dụ \"Mua thêm ₫35.000 để dùng mã này\".</p>"),
        new(CmsKind.Help, "tro-giup-thanh-toan-that-bai", "Thanh toán online thất bại nhưng đã bị trừ tiền", "Thanh toán", 1,
            "<p>Hệ thống tự đối chiếu với cổng thanh toán. Nếu cổng xác nhận đã trừ tiền, đơn sẽ được ghi nhận đã thanh toán; nếu đơn đã huỷ, tiền được hoàn về nguồn thanh toán.</p>"),
        new(CmsKind.Help, "tro-giup-vi-shophub", "Ví Chợ Tết dùng để làm gì?", "Thanh toán", 2,
            "<p>Ví Chợ Tết nhận tiền hoàn của đơn COD, dùng để thanh toán đơn hàng (cần mật khẩu ví 6 số) và rút về tài khoản ngân hàng đã xác minh.</p>"),
        new(CmsKind.Help, "tro-giup-theo-doi-van-don", "Theo dõi đơn hàng đang giao ở đâu?", "Vận chuyển", 1,
            "<p>Vào Đơn mua → chi tiết đơn để xem hành trình, hoặc nhập mã vận đơn tại trang Tra cứu vận đơn.</p>"),
        new(CmsKind.Help, "tro-giup-tra-hang", "Hàng nhận được bị lỗi, tôi phải làm gì?", "Trả hàng & hoàn tiền", 1,
            "<p>Trong 15 ngày kể từ khi nhận hàng, vào chi tiết đơn → Trả hàng/Hoàn tiền, chọn sản phẩm, lý do và đính kèm ảnh / video. Xem thêm Chính sách trả hàng & hoàn tiền.</p>"),
        new(CmsKind.Help, "tro-giup-dang-ky-ban-hang", "Đăng ký bán hàng trên Chợ Tết Công đoàn", "Người bán", 1,
            "<p>Vào Kênh Người Bán → Đăng ký shop, khai thông tin shop, kho lấy hàng, giấy tờ (CCCD hoặc giấy phép kinh doanh) và tài khoản ngân hàng. Sàn duyệt trong 1–2 ngày làm việc.</p>"),
        new(CmsKind.Help, "tro-giup-diem-phat", "Điểm phạt người bán là gì?", "Người bán", 2,
            "<p>Điểm phạt ghi cho người bán giao trễ, huỷ đơn, đăng hàng vi phạm. Điểm có thời hạn; vượt ngưỡng sẽ bị hạn chế hiển thị, cấm tham gia chiến dịch hoặc khoá shop. Xem tại Kênh Người Bán → Dữ liệu & phân tích → Hiệu quả hoạt động.</p>"),
    ];
}
