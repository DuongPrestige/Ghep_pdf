# Đặc tả giao diện — Module Ghép lẻ PDF

Tài liệu đi kèm `docs/composer/PRD.md` và `docs/composer/TECH_SPEC.md`. Phần "Cập nhật v1.3" mô tả giao diện hiện tại; các mục còn lại là đặc tả gốc của MVP.

## Nguyên tắc thiết kế

- Trực quan, ưu tiên thao tác bằng chuột và thumbnail.
- Hiển thị đồng thời mọi file và mọi trang trong một vùng cuộn.
- Không bắt nhập số trang thủ công cho thao tác chính.
- Phù hợp màn hình từ 1366×768 và hỗ trợ DPI cao.
- Các khu vực có thể resize; ưu tiên hiệu năng khi có nhiều thumbnail.
- Selection chỉ là trạng thái chuẩn bị; tick trang không tự thêm vào Output Tray.

## Bố cục màn hình chính

```text
┌──────────────────────────────────────────────────────────────────────────────┐
│ Thanh lệnh: TỆP PDF | PHIÊN | CHỌN TRANG | CHẾ ĐỘ | CỠ ẢNH | CHỈNH SỬA | ĐẦU RA ·· KHÁC: Check update | Mở log | Đơn TikTok | v1.5.0 │
├──────────────────────────────────────────────────────┬───────────────────────┤
│ SOURCE WORKSPACE (70–75%)                            │ OUTPUT TRAY (25–30%)  │
│                                                      │                       │
│ A.pdf — 6 trang — đang chọn 2                        │ Group 1               │
│ [1] [2] [✓3] [✓4] [5] [6]                           │ 01 A.pdf — Trang 3   │
│                                                      │ 02 A.pdf — Trang 4   │
│ B.pdf — 5 trang — đang chọn 3                        │                       │
│ [✓1] [✓2] [✓3] [4] [5]                              │ Tổng: 2 trang        │
├──────────────────────────────────────────────────────┴───────────────────────┤
│ File: 2 | Trang nguồn: 11 | Đang chọn: 5 | Đầu ra: 2 | Render: sẵn sàng   │
└──────────────────────────────────────────────────────────────────────────────┘
```

Source Workspace và Output Tray nằm trong splitter. Output Tray có thể thu gọn.

## Toolbar

Phần đầu cửa sổ chỉ có một **thanh lệnh** nền trắng (TASK-091; tên phiên và dấu `*` chưa lưu nằm ở tiêu đề cửa sổ Windows), chia nhóm có nhãn nhỏ, mỗi nhóm một màu:
  - **TỆP PDF**: **+ Thêm PDF** (trắng).
  - **PHIÊN LÀM VIỆC**: **Phiên mới**, **Mở phiên**, **Lưu phiên** (xanh nhạt).
  - **CHỌN TRANG · Đang chọn N trang**: **Chọn tất cả**, **Bỏ chọn**, **Thêm vào đầu ra** (xanh đậm, nổi bật, chỉ bật khi có trang được chọn).
  - **CHẾ ĐỘ**: **Ghép 2 mặt** (tím nhạt; bật thì nền tím).
  - **CỠ ẢNH**: slider zoom thumbnail.
  - **CHỈNH SỬA**: **Hoàn tác**, **Làm lại**.
  - **ĐẦU RA**: **Xem trước đầu ra** (xanh ngọc nhạt), **Xuất PDF** (xanh lá đậm).
  - **KHÁC** (sát góc phải): **Check update**, **Mở log** (mở thư mục log), **Đơn TikTok** (đỏ hồng) và nhãn phiên bản `vX.Y.Z` (chữ xanh, nền xanh nhạt).
- Mọi nút trong cửa sổ bo góc 6px, sáng/tối nhẹ khi rê chuột, mờ khi bị tắt.
- Tiêu đề vùng **Tất cả file và trang** (vạch xanh, chip số file · số trang), **Khay đầu ra** (vạch xanh lá, chip số trang), **Khay 2 mặt** (vạch tím).
- Nút **Xóa file** chung trên toolbar đã bỏ (chưa từng có chức năng); xóa file bằng nút **Xóa** ở từng file.

## Source Workspace

- Các file hiển thị nối tiếp theo chiều dọc; mỗi file là một section.
- Header section có tên file, tổng trang, số trang đang chọn và tổng lượt các trang của file đã xuất hiện trong đầu ra.
- Cho phép collapse, chọn/bỏ chọn tất cả và xóa file khỏi phiên.
- Có thể kéo đổi thứ tự file nếu tính năng này được triển khai; thứ tự file quyết định thứ tự mặc định khi thêm nhiều trang.
- Xóa file có item trong đầu ra phải cảnh báo và không âm thầm xóa item.

## Thumbnail Card

Mỗi card gồm preview, số trang, dấu tick, badge số lần đã có trong đầu ra và nút kính lúp khi hover.

| Trạng thái | Biểu hiện |
|---|---|
| Default | Viền trung tính, không tick |
| Hover | Viền/nền nổi bật nhẹ, hiện nút preview |
| Selected | Viền nhấn và dấu tick |
| Added to output | Badge `×N`, không đồng nghĩa đang chọn |
| Selected + Added | Đồng thời có tick và badge |
| Loading | Skeleton/progress, không khóa phần khác |
| Error | Placeholder lỗi và nút thử lại |
| Locked PDF | Biểu tượng khóa, yêu cầu mật khẩu trước render |

## Chọn trang

- Click: chọn hoặc bỏ chọn một trang.
- Ctrl+Click: thêm/bớt trang rời rạc khỏi selection.
- Shift+Click: chọn dải từ anchor gần nhất trong cùng file.
- Chọn tất cả/bỏ chọn toàn bộ trong một file; toolbar áp dụng theo phạm vi hiện tại.
- Trang đang chọn hiện số thứ tự chọn (1, 2, 3…) ở góc trên trái thumbnail (và ở lưới xem trước file); **Thêm vào đầu ra** thêm theo đúng thứ tự số này. Bỏ chọn một trang thì các số sau dồn lên.
- Selection không tự động thêm hoặc xóa item trong Output Tray.

## Zoom thumbnail

- Slider và ba preset: Nhỏ, Vừa, Lớn.
- Ctrl + con lăn chuột.
- Zoom không làm mất selection và giữ vị trí cuộn gần trang đang nhìn.

## Preview lớn

- Mở bằng double click, nút kính lúp hoặc Enter.
- Modal/panel nổi có Trang trước, Trang sau, Zoom, Fit Width, Fit Height và rotate tạm để xem.
- Có thể chọn/bỏ chọn trang ngay trong preview.
- Đóng preview không thay đổi selection ngoài thao tác người dùng đã thực hiện.

## Output Tray

Output Tray là nguồn sự thật duy nhất của nội dung và thứ tự PDF xuất.

Mỗi item hiển thị số thứ tự đầu ra, tên file nguồn, số trang nguồn, group chứa item và thumbnail nhỏ khi ở chế độ thumbnail.

Hỗ trợ:

- Kéo thả item/group và hiển thị vị trí thả.
- Chọn một hoặc nhiều item; xóa item hoặc cả group.
- Nhân bản một trang, nhiều trang hoặc group; số lượng 1–999.
- Chèn bản sao sau bản gốc hoặc cuối danh sách.
- Collapse và di chuyển group.
- Hiển thị tổng số trang, cập nhật số thứ tự sau mọi thay đổi.

### Cập nhật v1.3

- Cửa sổ chính mở ở chế độ phóng to; chữ 14px; các vùng là thẻ bo góc giống dialog TikTok.
- Output Tray hiển thị dạng lưới thumbnail (WrapPanel), màu theo group. Kéo thả: thả vào nửa trái trang đích là đứng trước, nửa phải là đứng sau; kéo tên group để chuyển cả group.
- Màn **Xem trước đầu ra**: thanh công cụ gom nhóm (**Lưới tất cả trang**, **Xem 1 trang**, nhân bản, đưa lên trước / ra sau, xóa), lưới cuộn được, kéo thả như Output Tray.
- Ô **Tìm** lọc file nguồn không phân biệt dấu và hoa thường.
- Thêm file đã có (cùng đường dẫn hoặc cùng fingerprint) bị bỏ qua và báo ở status bar.
- Thumbnail chỉ render khi nằm trong khoảng một màn hình quanh vùng đang xem (`RenderWhenVisibleBehavior`).

### Ghép 2 mặt (thêm 2026-11-12, PRD mục 25)

```text
Toolbar: … | [Thêm mặt 1 / Thêm mặt 2] | [Ghép 2 mặt]▣ | … | Xuất PDF
┌ Khay 2 mặt ─────────────────────────────── 3 cặp · mặt 1: 13 trang · mặt 2: 13 trang ┐
│ Chưa xuất được: thiếu mặt 2: cặp 3                                       (chữ đỏ)  │
│ ▌Cặp 1 · CONGB.pdf  Khớp                                  ▲ ▼ Nhân bản Xóa │
│ ▌Mặt 1 · 3 trang                  [Thay] │ Mặt 2 · 3 trang                  [Thay] │
│ ▌[1][2][3]                               │ [1][2][3]                               │
│ ▌Cặp 2 · QUANG HUNG.pdf  Khớp …  Mặt 1 [4]…[7]  │  Mặt 2 [4]…[7]                    │
│ ▌Cặp 3 · DUONG DOMIC.pdf  Chờ mặt 2 (viền đỏ) … "Chọn trang mặt 2 (chữ ký) rồi bấm Thêm mặt 2" │
└──────────────────────────────────────────────────────────────────────────────────┘
```

- Nút bật/tắt **Ghép 2 mặt** nằm cạnh nút thêm. Khi bật: nút thêm đổi thành **Thêm mặt 1** / **Thêm mặt 2** (Enter cũng vậy), **Xuất PDF** xuất một file mặt 1 rồi mặt 2, **Xem trước đầu ra** bị tắt, status bar hiện "Đầu ra: N cặp, M tờ".
- Khay đầu ra thường được ẩn (không xóa) và thay bằng **Khay 2 mặt**: mỗi cặp một thẻ, vạch màu bên trái, tiêu đề `Cặp N · <file của trang mặt 1 đầu tiên>` và trạng thái (*Khớp* xanh lá; *Chờ mặt 2*, *Thiếu mặt 1*, *Lệch: mặt 1 có X trang, mặt 2 có Y trang* đỏ, viền thẻ đỏ).
- Hai cột **Mặt 1 · N trang** và **Mặt 2 · N trang**, mỗi cột có nút **Thay** (đang chọn trang: thay ngay; chưa chọn: nút thành **Hủy thay** nền cam và nút thêm trên toolbar thành **Thay mặt X · cặp N**, lần thêm kế tiếp/Enter sẽ thay mặt đó; mặt 2 chọn 1 trang thì tự lặp) và nút **Thêm** đặt trước nút Thay (cùng cách dùng nhưng nối trang vào cuối mặt, giữ trang cũ; nút đổi thành **Hủy thêm**, toolbar thành **Thêm vào mặt X · cặp N**; mặt 2 đang trống thì 1 trang tự lặp). Thumbnail nhỏ có số tròn là số tờ, nên trang cùng số ở hai cột in chung một tờ (trong file xuất, mặt 2 của tờ k là trang N + k).
- Nút của cặp: **▲** / **▼** (đổi thứ tự cặp), **Nhân bản** (chèn bản sao ngay sau), **Xóa**.
- Badge `×N` trên thumbnail nguồn đếm số lần trang có trong khay của chế độ đang bật.

## Group

- Mỗi lần bấm **Thêm vào đầu ra** tạo một group mới ở cuối tray.
- Group giữ thứ tự trang của lần thêm.
- Nhân bản group tạo bản sao đầy đủ và đúng thứ tự nội bộ.
- Một trang nguồn có thể xuất hiện trong nhiều group và nhiều lần trong cùng đầu ra.

## Ví dụ UI bắt buộc

Để tạo:

```text
A3, A4, B1, B2, B3, B4, B5, B1, B2, B3
```

Người dùng:

1. Chọn A3–A4, bấm **Thêm vào đầu ra** → Group 1.
2. Chọn B1–B3, thêm → Group 2.
3. Chọn B4–B5, thêm → Group 3.
4. Chọn lại B1–B3 và thêm, hoặc nhân bản Group 2 → Group 4.
5. Tray hiển thị 10 item đúng thứ tự trên; badge B1–B3 là `×2`.

## Dialog xuất PDF

- Chọn tên file và thư mục; hiển thị tổng số trang.
- Nếu tray rỗng, chặn export và giải thích cách thêm trang.
- Không cho chọn chính file nguồn làm đích.
- Trong lúc xuất hiển thị progress và tùy chọn hủy nếu an toàn.
- Thành công hiển thị **Mở thư mục**, **Mở bằng Foxit**, **Đóng**.

## Status Bar

Hiển thị tổng file, tổng trang nguồn, số trang đang chọn, tổng trang đầu ra, trạng thái render và trạng thái/progress export. Thông báo **Phục hồi / Bỏ qua** nằm trong khung vàng; góc phải ghi **PDF Page Composer vX.Y.Z**.

## Empty State và Error State

- Chưa import: hướng dẫn kéo thả hoặc bấm **Thêm PDF**.
- PDF lỗi: tên file, lý do và tùy chọn bỏ qua/thử lại.
- PDF có mật khẩu: hộp nhập mật khẩu hoặc bỏ qua; không lưu plain text.
- File bị thiếu: đánh dấu, cho chọn lại đường dẫn, giữ item đầu ra cho tới khi xác nhận.
- Không tìm thấy Foxit: chọn executable hoặc mở bằng viewer mặc định.
- Export thất bại: thông báo dễ hiểu, chi tiết trong log và không để lại file đích hỏng.

## Phím tắt

| Phím | Chức năng | Trạng thái |
|---|---|---|
| Click / Ctrl+Click / Shift+Click | Chọn một trang / thêm bớt từng trang / chọn dải trang | Đã có |
| Enter | Thêm các trang đang chọn vào đầu ra (khi có trang được chọn và không gõ trong ô chữ); nếu không có trang chọn thì mở preview trang đang focus | Đã có |
| Esc | Đóng preview | Đã có |
| Ctrl+con lăn | Zoom thumbnail | Đã có |
| Nháy đúp thumbnail | Xem lớn | Đã có |
| Ctrl+O | Mở phiên đã lưu (`.ppc`) | Đã có (nút **Mở phiên**; thêm PDF dùng nút **Thêm PDF**) |
| Ctrl+A / Ctrl+Shift+A | Chọn / bỏ chọn tất cả trong phạm vi | Kế hoạch |
| Ctrl+D | Nhân bản item/group | Kế hoạch |
| Delete | Xóa khỏi Output Tray | Kế hoạch |
| Ctrl+Z / Ctrl+Y | Undo / Redo | Kế hoạch (đang dùng nút **Hoàn tác / Làm lại**) |
| X / Alt+F4 | Đóng ứng dụng: luôn hỏi lại; còn thay đổi chưa lưu thì hỏi Lưu / Không lưu / Hủy | Đã có |
| Ctrl+N | Phiên mới (hỏi Lưu / Không lưu / Hủy nếu phiên hiện tại chưa lưu) | Đã có (nút **Phiên mới**) |
| Ctrl+S / Ctrl+Shift+S | Lưu phiên / Lưu phiên thành file khác | Đã có (nút **Lưu phiên**; tiêu đề cửa sổ hiện tên file, `*` khi có thay đổi chưa lưu) |
| Ctrl+E | Xuất PDF | Kế hoạch |
