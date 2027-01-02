# Đồng bộ thao tác và hộp thoại xác nhận

## Mục tiêu

Thao tác từ các cửa sổ giả lập được gửi đến đầy đủ các tiến trình đã chọn, chạy song song tối đa 4 tiến trình độc lập cùng lúc (không chiếm chuột, không giãn cách giữa các tiến trình khác nhau). Tự bấm Đồng ý, Có, Xác nhận, Yes hoặc OK khi xuất hiện hộp xác nhận, rồi tiếp tục xử lý thông báo kế tiếp.

## Phạm vi

- Sửa luồng menu Tất cả, Flow và Tiện ích để lỗi một tiến trình được ghi nhận và không làm dừng toàn bộ lượt chạy.
- Chờ menu sẵn sàng, lấy lại phần tử sau mỗi lần mở và truyền lỗi UI Automation về kết quả.
- Dùng chung xử lý hộp thoại cho các nút thực thi trong Premium, Lịch tự động, Script Train và Cài đặt.
- Chờ thêm sau mọi nút xác nhận, kể cả OK, với thời hạn hữu hạn và hỗ trợ Dừng.
- Chỉ nhận diện hộp xác nhận hoặc thông báo đơn giản thuộc đúng tiến trình. Giữ nguyên các hộp chọn tệp và nhập liệu.
- Không gửi lại lệnh mua khi kết quả thực thi còn chưa rõ.

## Thứ tự thực hiện

1. Sửa bộ xử lý hộp thoại và cách chờ lệnh UI Automation.
2. Sửa mở menu, kích hoạt mục và nối các luồng giả lập vào bộ xử lý chung.
3. Kiểm tra bằng ứng dụng thử riêng cho menu, chuỗi Đồng ý/Yes/OK, thông báo đến trễ, hủy thao tác và lỗi từng tiến trình.
4. Build Release vào thư mục App sau khi kiểm tra đạt.

## Điều kiện hoàn tất

Build không lỗi. Kiểm tra tự động chứng minh mỗi ứng dụng thử nhận đúng một lệnh, chuỗi hộp thoại được xử lý và hộp nhập liệu được giữ lại. Không thực hiện giao dịch trên tài khoản thật trong quá trình kiểm tra.

## Quyết định

Yêu cầu và cấu trúc mã hiện tại đã xác định đủ phạm vi. Không thay đổi bố cục giao diện. Nút thực thi chờ hộp đầu 1,2 giây, tăng lên 2 giây khi lệnh đang chờ modal. Ô chọn thông thường chờ 180 ms để giữ tốc độ đồng bộ. Sau mỗi xác nhận, hệ thống chờ thêm 3,5 giây và giới hạn toàn chuỗi 15 giây.
