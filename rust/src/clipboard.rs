use base64::engine::general_purpose::STANDARD;
use base64::Engine;
use image::ImageFormat;
use windows::Win32::Foundation::{HANDLE, HWND};
use windows::Win32::Graphics::Gdi::{BITMAPINFOHEADER, BI_RGB};
use windows::Win32::System::DataExchange::{CloseClipboard, EmptyClipboard, OpenClipboard, SetClipboardData};
use windows::Win32::System::Memory::{GlobalAlloc, GlobalLock, GlobalUnlock, GMEM_MOVEABLE};

const CF_DIB: u32 = 8;

pub fn copy_png_data_url_to_clipboard(data_url: &str) -> Result<(), String> {
    if data_url.trim().is_empty() {
        return Err("圖片資料為空".to_string());
    }
    let b64 = match data_url.find(',') {
        Some(idx) => &data_url[idx + 1..],
        None => data_url,
    };
    let png_bytes = STANDARD.decode(b64.trim()).map_err(|e| format!("Base64 decode failed: {}", e))?;
    let img = image::load_from_memory_with_format(&png_bytes, ImageFormat::Png)
        .map_err(|e| format!("PNG decode failed: {}", e))?
        .to_rgba8();

    let w = img.width() as usize;
    let h = img.height() as usize;
    let hdr_size = std::mem::size_of::<BITMAPINFOHEADER>();
    let pixels_size = w * h * 4;
    let total = hdr_size + pixels_size;

    let bih = BITMAPINFOHEADER {
        biSize: hdr_size as u32,
        biWidth: w as i32,
        biHeight: h as i32, // bottom-up DIB
        biPlanes: 1,
        biBitCount: 32,
        biCompression: BI_RGB.0,
        biSizeImage: pixels_size as u32,
        biXPelsPerMeter: 0,
        biYPelsPerMeter: 0,
        biClrUsed: 0,
        biClrImportant: 0,
    };

    unsafe {
        let hmem = GlobalAlloc(GMEM_MOVEABLE, total).map_err(|e| format!("GlobalAlloc failed: {}", e))?;
        let ptr = GlobalLock(hmem) as *mut u8;
        if ptr.is_null() {
            return Err("GlobalLock failed".to_string());
        }
        std::ptr::copy_nonoverlapping(&bih as *const BITMAPINFOHEADER as *const u8, ptr, hdr_size);
        let dst = std::slice::from_raw_parts_mut(ptr.add(hdr_size), pixels_size);
        for y in 0..h {
            let src_y = h - 1 - y;
            for x in 0..w {
                let p = img.get_pixel(x as u32, src_y as u32);
                let idx = (y * w + x) * 4;
                dst[idx] = p[2];     // B
                dst[idx + 1] = p[1]; // G
                dst[idx + 2] = p[0]; // R
                dst[idx + 3] = p[3]; // A
            }
        }
        let _ = GlobalUnlock(hmem);

        if OpenClipboard(HWND(std::ptr::null_mut())).is_err() {
            return Err("OpenClipboard failed".to_string());
        }
        let _ = EmptyClipboard();
        let res = SetClipboardData(CF_DIB, HANDLE(hmem.0));
        let _ = CloseClipboard();
        res.map_err(|e| format!("SetClipboardData failed: {}", e))?;
    }
    Ok(())
}
