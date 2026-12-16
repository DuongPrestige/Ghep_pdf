# Lịch sử phiên bản

Mỗi phiên bản là một GitHub Release `vX.Y.Z` có file `PDFPageComposer-vX.Y.Z.zip`. Máy người dùng nhận bản mới qua nút **Check update** (xem `docs/update/`).

## 1.5.2 — 2026-12-16

- Log chuyển về `%LOCALAPPDATA%\PDFPageComposer\logs`, luôn ghi được dù app cài ở đâu; nút **Mở log** trên thanh lệnh mở thư mục này để gửi khi báo lỗi.
- Xuất PDF lỗi thì hiện hộp thông báo ghi lý do và đường dẫn file nguồn gây lỗi (thiếu file, file đã thay đổi, file bị khóa hoặc không đọc được), không chỉ ở thanh trạng thái.
- Lỗi không mong muốn được ghi log và hiện hộp thông báo thay vì tắt ứng dụng mà không báo gì.
- Log ghi thêm thông tin máy lúc khởi động, quá trình xuất, lỗi import, lỗi hiển thị trang, file nguồn bị thiếu khi mở phiên.

## 1.5.1 — 2026-12-10

- Bấm **X** đóng ứng dụng thì được hỏi lại; còn thay đổi chưa lưu thì hỏi **Có** (lưu rồi đóng) / **Không** / **Hủy**.
- Giao diện mới: thanh lệnh chia nhóm có màu riêng (Phiên làm việc xanh nhạt, **Thêm vào đầu ra** xanh đậm, **Ghép 2 mặt** tím, **Xuất PDF** xanh lá), nút bo góc; **Check update**, **Đơn TikTok** và số phiên bản ở góc phải.
- Tiêu đề vùng **Tất cả file và trang** / **Khay đầu ra** có vạch màu và ô đếm số file, số trang; thông báo **Phục hồi** nổi bật hơn.
- Bỏ nút **Xóa file** chung trên thanh công cụ (không có chức năng); xóa file bằng nút **Xóa** ở từng file.

## 1.5.0 — 2026-12-10

- Ghép lẻ: khay đầu ra không còn giật khi có nhiều trang (chọn trang, thêm, xóa, di chuyển chỉ cập nhật đúng các thẻ thay đổi).
- Trang đang chọn hiện số **1, 2, 3…** theo thứ tự bấm chọn (thay dấu ✓); **Thêm vào đầu ra** thêm đúng theo thứ tự đó, kể cả khi chọn từ nhiều file.
- **Lưu phiên** (Ctrl+S) lưu file nguồn, khay đầu ra và các cặp 2 mặt thành file `.ppc`; **Mở phiên** (Ctrl+O) hoặc kéo file `.ppc` vào cửa sổ để làm tiếp. PDF chuyển cùng thư mục với file `.ppc` được tự tìm lại.
- **Phiên mới** (Ctrl+N) bắt đầu phiên trống; phiên hiện tại chưa lưu thì hỏi Có / Không / Hủy. Tiêu đề cửa sổ hiện tên phiên và dấu `*` khi còn thay đổi chưa lưu.
- Khay đầu ra tự cuộn xuống tới các trang vừa thêm.

## 1.4.0 — 2026-11-12

- Ghép lẻ: chế độ mới **Ghép 2 mặt** cho card 2 mặt. Mỗi đơn là một cặp: chọn trang ảnh → **Thêm mặt 1**, chọn trang chữ ký → **Thêm mặt 2** (chọn 1 trang chữ ký thì tự lặp cho đủ số trang mặt 1).
- **Xuất PDF** ở chế độ này cho một file: mặt 1 của mọi cặp trước, rồi mặt 2 cùng thứ tự; thanh trạng thái ghi khoảng trang của từng mặt.
- Cặp thiếu mặt 2 hoặc hai mặt khác số trang có viền đỏ và chặn xuất. Mỗi mặt có nút **Thay** và **Thêm**; mỗi cặp có **▲ ▼**, **Nhân bản**, **Xóa**, dùng được **Hoàn tác**.
- Khay đầu ra thường được giữ nguyên khi bật/tắt chế độ; khay 2 mặt được tự lưu và phục hồi như khay thường.

## 1.3.4 — 2026-11-09

- Đơn TikTok **Thủ công** (card A4/A5, photobooth, mini album, in theo yêu cầu, 2 mặt…): nút **Chọn file** để tự thêm file PDF, mọi món thủ công của đơn chung một ô. Có file thì đơn thành **Sẵn sàng** và được gộp chung file in với card 1 mặt.
- File PDF ngoài kho được chép vào thư mục `_ThuCong` trong kho PDF, nên xóa hoặc di chuyển file gốc vẫn in được. **Quét kho** bỏ qua thư mục này.
- Gợi ý SKU: photobooth và mini album là **Thủ công** (trước là Bỏ qua).
- Tab Đơn hàng: tô màu cả dòng theo nhóm (đã tạo file in xanh da trời, thủ công tím, có ghi chú cam, đã in giấy xanh lá; dòng bôi đen màu vàng).
- Nút **Đã in** trên từng dòng và **Đánh dấu đã in** cho nhiều dòng để đánh dấu đơn đã in ra giấy.
- Cột File in hẹp lại, cột nút **Thao tác** không còn bị che ở mép phải.
- Database TikTok lên phiên bản 7 (tự nâng cấp khi mở app; bản cũ 1.3.3 không mở được database mới).

## 1.3.3 — 2026-10-18

- Đơn TikTok: đơn có nhiều bộ card được tách theo từng bộ trong **Xem trước file in**, mỗi bộ có nút **Đổi file bộ này**.
- Hộp **Xem / chọn file**: các bộ card hiện thành nút **Bộ 1**, **Bộ 2**… kèm tên sản phẩm, bấm để chọn bộ cần sửa.

## 1.3.2 — 2026-10-18

- Đơn TikTok: ô **Tìm mã đơn / sản phẩm** ở tab Đơn hàng (tìm một phần mã đơn hoặc tên sản phẩm, phân loại, không cần dấu; tìm trong mọi nhóm).
- Tài liệu được tách theo module (`docs/composer`, `docs/tiktok`, `docs/update`).

## 1.3.1 — 2026-10-17

- Logo mới cho file exe, thanh taskbar và mọi cửa sổ.

## 1.3.0 — 2026-10-17

**Đơn TikTok (module mới)**

- Import file CSV đơn hàng từ TikTok Seller Center, nhiều shop; chống trùng, đơn đã tạo file in không bị in lại khi import file mới.
- Cấu hình SKU có gợi ý tự động và alias idol; quét kho PDF theo tên `IDOL - N PAGE - dd.MM.pdf`.
- Tự chọn ảnh mới nhất của idol cho đủ số trang; tự chọn file / trang bằng tay, thêm PDF ngoài kho, in nhiều hoặc ít trang hơn số card.
- Xem trước file in, bỏ đơn khỏi lô, tạo file in, trang trắng giữa đơn phức tạp.
- Lịch sử lô import và lô in, bỏ đánh dấu, tạo lại, xóa lần import, xuất danh sách đơn ra CSV (gồm "Đơn chưa làm file in").
- Hiển thị đơn theo đúng thứ tự file CSV, copy mã đơn bằng nút hoặc nháy đúp.

**Ghép lẻ**

- Giao diện mới, mở toàn màn hình, chữ lớn hơn; khay đầu ra dạng lưới.
- Kéo thả trang (đặt trước / sau), màn xem trước đầu ra mới.
- Phím Enter thêm trang đang chọn vào đầu ra.
- Tìm file không dấu; không thêm file đã có.
- Thumbnail chỉ render khi cuộn tới, nhẹ hơn khi mở nhiều file.

## 1.2.0 — 2026-07-28

- Mỗi nhóm trong khay đầu ra có màu riêng.
- Nút nhân bản cả nhóm; bỏ chọn trang nguồn sau khi thêm vào đầu ra; hiện số trang đang chọn trên nút thêm.

## 1.1.0 — 2026-07-17

- Sửa nhanh trang trong màn xem trước đầu ra (nhân bản, di chuyển, xóa).
- Check update đọc sẵn `latest.json` trên GitHub, không cần tự cấu hình link.

## 1.0.0 — 2026-07-17

- Bản đầu tiên: import nhiều PDF, thumbnail, chọn trang, khay đầu ra theo nhóm, nhân bản, sắp xếp, hoàn tác, xuất PDF và mở bằng Foxit, tự lưu phục hồi, nút **Check update**.
