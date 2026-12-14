# Phát hành bản Việt hóa qua GitHub Releases

Dùng release công khai có tag cố định `packages` trong cùng repo với bản cập nhật Launcher.
Đặt release này là **pre-release**, không đánh dấu Latest để không che bản setup trong `releases/latest`.
Launcher tải `https://github.com/TruongGiangg/GameTranslationLauncher/releases/download/packages/catalog.json`.

1. Tạo lại từng thư mục `games/<slug>/dist/launcher` bằng pipeline tương ứng.
   Chỉ giữ file phát hành trong thư mục này. Tăng `packageVersion` dạng `major.minor.patch` khi thay đổi nội dung.
   Không thay nội dung của phiên bản đã phát hành vì máy có cache sẽ bỏ qua.
2. Từ thư mục gốc workspace trên Windows có Node.js 22+ và bsdtar của Windows, chạy:

```powershell
node scripts/build-remote-catalog.js TruongGiangg GameTranslationLauncher packages
```

3. Kiểm tra `dist/remote/catalog.json`. Mỗi phần tử của mảng có `gameId`, `packageVersion`,
   `manifestUrl`, `manifestSha256`, `payloadUrl`, `payloadSha256`, `sizeBytes` (số byte ZIP).
   Hai asset là `<gameId>-<packageVersion>.json` và `<gameId>-<packageVersion>.zip`.
   ZIP chứa `launcher-package.json` ở thư mục gốc. SHA-256 là chuỗi hex chữ thường.
4. Sau khi kiểm tra quyền phát hành và nội dung, tải thủ công các cặp asset mới lên release đã có.
   Ví dụ cho một phiên bản, thay tên file cho từng game mới hoặc thay đổi:

```powershell
$repo = 'TruongGiangg/GameTranslationLauncher'
gh release upload packages dist/remote/tiny-eden-1.0.0.json dist/remote/tiny-eden-1.0.0.zip --repo $repo
```

5. Đối chiếu hash các asset trên release với catalog, kể cả các bản giữ nguyên.
   Chỉ sau khi đủ tất cả asset, tải catalog lên cuối cùng:

```powershell
gh release upload packages dist/remote/catalog.json --repo $repo --clobber
```

Mở lại Launcher để kiểm tra game mới và cập nhật. Khi mất mạng, Launcher dùng gói đi kèm
và các bản đã tải, xác minh thành công trong `%LOCALAPPDATA%/GameTranslationLauncher/packages`.
Gỡ một mục khỏi catalog không xóa cache đã cài trên máy người dùng.
