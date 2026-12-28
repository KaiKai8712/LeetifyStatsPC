fn main() {
    #[cfg(target_os = "windows")]
    {
        let mut res = winres::WindowsResource::new();
        if std::path::Path::new("assets/app.ico").exists() {
            res.set_icon("assets/app.ico");
        }
        res.set("ProductName", "LeetifyStatsPC V4-Rust");
        res.set("FileDescription", "LeetifyStatsPC V4-Rust — CS2 Analytics Terminal");
        res.set("FileVersion", "4.0.0.0");
        res.set("ProductVersion", "4.0.0.0");
        let _ = res.compile();
    }
}
