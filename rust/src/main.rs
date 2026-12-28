#![windows_subsystem = "windows"]

mod api;
mod clipboard;
mod gsi;
mod scrapers;
mod state;
mod updater;

use std::cell::RefCell;
use std::fs;
use std::path::PathBuf;
use std::sync::mpsc::{self, Receiver, Sender};
use std::sync::OnceLock;
use std::time::Duration;

use base64::engine::general_purpose::STANDARD;
use base64::Engine;
use serde_json::{json, Value};
use webview2_com::Microsoft::Web::WebView2::Win32::*;
use webview2_com::*;
use windows::core::{w, HSTRING, PCWSTR};
use windows::Win32::Foundation::{COLORREF, HWND, LPARAM, LRESULT, RECT, WPARAM};
use windows::Win32::Graphics::Dwm::{DwmSetWindowAttribute, DWMWINDOWATTRIBUTE};
use windows::Win32::Graphics::Gdi::{InvalidateRect, UpdateWindow};
use windows::Win32::System::Com::{CoInitializeEx, CoTaskMemFree, COINIT_APARTMENTTHREADED};
use windows::Win32::System::LibraryLoader::GetModuleHandleW;
use windows::Win32::System::Threading::{
    CreateEventW, CreateMutexW, OpenEventW, SetEvent, WaitForSingleObject, EVENT_MODIFY_STATE,
    INFINITE,
};
use windows::Win32::UI::Shell::{
    ShellExecuteW, Shell_NotifyIconW, NIF_ICON, NIF_INFO, NIF_MESSAGE, NIF_TIP, NIIF_INFO,
    NIM_ADD, NIM_DELETE, NIM_MODIFY, NOTIFYICONDATAW,
};
use windows::Win32::UI::WindowsAndMessaging::*;

use crate::api::{translate_status_to_en, ApiClient};
use crate::clipboard::copy_png_data_url_to_clipboard;
use crate::gsi::{build_gsi_status_payload, install_cs2_gsi_config, spawn_gsi_listener};
use crate::scrapers::{build_external_extractor_js, INNER_STATS_OBSERVER_JS, MATCH_TABLE_DOM_SCRAPER_JS};
use crate::state::{
    extract_match_player_steam64s, extract_steam64_from_text, get_match_id, get_player_name,
    get_player_sid, is_full_match_roster, is_valid_uuid, profile_has_au, AppState, SharedState,
    APP_VERSION, GITHUB_REPO_URL, LEETIFY_MATCH_BASE, LEETIFY_PROFILE_BASE,
};
use crate::updater::{apply_update, build_update_status_payload, check_for_updates};

const WM_UI_CMD: u32 = WM_APP + 10;
const WM_TRAY: u32 = WM_APP + 20;
const TRAY_CMD_OPEN: usize = 1001;
const TRAY_CMD_SYNC: usize = 1002;
const TRAY_CMD_EXIT: usize = 1003;

enum UiCommand {
    PostToDash(Value),
    SetTitle(String),
    ApplyDwmTheme { dark: bool },
    SetSplitMode(i32),
    NavigateLeetify(String),
    NavigateScraper(String),
    ExecLeetifyScript { js: String, tag: String, sid: String, source_key: String, source_label: String },
    ExecScraperScript { js: String, sid: String },
    RestoreFromTray,
    ShowBalloon { title: String, text: String },
    ExitApp,
}

struct HostRuntime {
    hwnd: HWND,
    state: SharedState,
    api: ApiClient,
    tx: Sender<UiCommand>,
    rx: Receiver<UiCommand>,
    dash_ctrl: Option<ICoreWebView2Controller>,
    dash_wv: Option<ICoreWebView2>,
    leetify_ctrl: Option<ICoreWebView2Controller>,
    leetify_wv: Option<ICoreWebView2>,
    scraper_ctrl: Option<ICoreWebView2Controller>,
    scraper_wv: Option<ICoreWebView2>,
    env: Option<ICoreWebView2Environment>,
    tray_added: bool,
}

static TOKIO_RT: OnceLock<tokio::runtime::Runtime> = OnceLock::new();
thread_local! {
    static HOST: RefCell<Option<HostRuntime>> = const { RefCell::new(None) };
}

fn rt() -> &'static tokio::runtime::Runtime {
    TOKIO_RT.get_or_init(|| {
        tokio::runtime::Builder::new_multi_thread()
            .enable_all()
            .build()
            .expect("Failed to start Tokio runtime")
    })
}

fn send_ui(hwnd_raw: isize, tx: &Sender<UiCommand>, cmd: UiCommand) {
    let _ = tx.send(cmd);
    unsafe {
        let _ = PostMessageW(HWND(hwnd_raw as *mut _), WM_UI_CMD, WPARAM(0), LPARAM(0));
    }
}

fn post_to_dash(hwnd_raw: isize, tx: &Sender<UiCommand>, payload: Value) {
    send_ui(hwnd_raw, tx, UiCommand::PostToDash(payload));
}

fn main() {
    unsafe {
        let _ = CoInitializeEx(None, COINIT_APARTMENTTHREADED);

        // Single-instance Mutex + Wake-Up Event
        let mutex_name = w!("Local\\LeetifyStatsPC_SingleInstance_v4_Rust");
        let event_name = w!("Local\\LeetifyStatsPC_WakeUpEvent_v4_Rust");
        let h_mutex = CreateMutexW(None, true, mutex_name);
        if windows::Win32::Foundation::GetLastError().0 == 183 {
            if let Ok(ev) = OpenEventW(EVENT_MODIFY_STATE, false, event_name) {
                let _ = SetEvent(ev);
            }
            return;
        }
        let h_wake = CreateEventW(None, false, false, event_name).ok();

        let exe_path = std::env::current_exe().unwrap_or_else(|_| PathBuf::from("."));
        let app_dir = exe_path.parent().map(|p| p.to_path_buf()).unwrap_or_else(|| PathBuf::from("."));
        let shared = AppState::new(app_dir.clone());
        let api = ApiClient::new();
        let (tx, rx) = mpsc::channel::<UiCommand>();

        let hinstance = GetModuleHandleW(None).unwrap_or_default();
        let class_name = w!("LeetifyStatsPC_Rust_MainWnd");
        let wc = WNDCLASSW {
            style: CS_HREDRAW | CS_VREDRAW,
            lpfnWndProc: Some(wnd_proc),
            hInstance: hinstance.into(),
            hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(),
            hIcon: LoadIconW(hinstance, PCWSTR(1 as *const u16))
                .or_else(|_| LoadIconW(None, IDI_APPLICATION))
                .unwrap_or_default(),
            lpszClassName: class_name,
            ..Default::default()
        };
        RegisterClassW(&wc);

        let screen_w = GetSystemMetrics(SM_CXSCREEN);
        let screen_h = GetSystemMetrics(SM_CYSCREEN);
        let win_w = 1380.min((screen_w - 60).max(960));
        let win_h = 860.min((screen_h - 80).max(640));
        let pos_x = ((screen_w - win_w) / 2).max(20);
        let pos_y = ((screen_h - win_h) / 2).max(20);

        let hwnd = CreateWindowExW(
            WINDOW_EX_STYLE::default(),
            class_name,
            w!("Leetify Stats PC V4-Rust — CS2 Analytics Terminal"),
            WS_OVERLAPPEDWINDOW | WS_VISIBLE,
            pos_x,
            pos_y,
            win_w,
            win_h,
            None,
            None,
            hinstance,
            None,
        )
        .expect("Failed to create window");

        apply_dwm_theme(hwnd, true);
        let tray_added = add_tray_icon(hwnd);

        // Background wake-up thread for single-instance relaunch
        if let Some(ev) = h_wake {
            let ev_raw = ev.0 as isize;
            let hwnd_raw = hwnd.0 as isize;
            let tx_wake = tx.clone();
            std::thread::spawn(move || loop {
                let res = WaitForSingleObject(windows::Win32::Foundation::HANDLE(ev_raw as *mut _), INFINITE);
                if res.0 == 0 {
                    send_ui(hwnd_raw, &tx_wake, UiCommand::RestoreFromTray);
                } else {
                    break;
                }
            });
        }

        let hwnd_raw = hwnd.0 as isize;
        let runtime = HostRuntime {
            hwnd,
            state: shared.clone(),
            api: api.clone(),
            tx: tx.clone(),
            rx,
            dash_ctrl: None,
            dash_wv: None,
            leetify_ctrl: None,
            leetify_wv: None,
            scraper_ctrl: None,
            scraper_wv: None,
            env: None,
            tray_added,
        };
        HOST.with(|h| *h.borrow_mut() = Some(runtime));

        // Start CS2 GSI loopback TcpListener (non-admin)
        {
            let st_gsi = shared.clone();
            let tx_gsi = tx.clone();
            let tx_sync = tx.clone();
            let st_sync = shared.clone();
            let api_sync = api.clone();
            rt().spawn(async move {
                spawn_gsi_listener(
                    st_gsi,
                    move |payload| {
                        post_to_dash(hwnd_raw, &tx_gsi, payload);
                    },
                    move || {
                        let st2 = st_sync.clone();
                        let api2 = api_sync.clone();
                        let tx2 = tx_sync.clone();
                        rt().spawn(async move {
                            sync_user_async(st2, api2, hwnd_raw, tx2, true).await;
                        });
                    },
                );
            });
        }

        // Start WebView2 environment & 3 controllers
        init_webview2_env(hwnd, shared.clone(), api.clone(), tx.clone());

        // Auto-sync timer (checks every 60s)
        {
            let st_t = shared.clone();
            let api_t = api.clone();
            let tx_t = tx.clone();
            rt().spawn(async move {
                let mut ticks = 0u32;
                loop {
                    tokio::time::sleep(Duration::from_secs(60)).await;
                    ticks += 1;
                    let should_sync = {
                        let st = st_t.lock().unwrap();
                        st.session.auto_sync
                            && !st.session.steam64.is_empty()
                            && ticks >= st.session.sync_interval_min.max(1)
                    };
                    if should_sync {
                        ticks = 0;
                        sync_user_async(st_t.clone(), api_t.clone(), hwnd_raw, tx_t.clone(), false).await;
                    }
                }
            });
        }

        let _ = InvalidateRect(hwnd, None, true);
        let _ = UpdateWindow(hwnd);

        let mut msg = MSG::default();
        while GetMessageW(&mut msg, None, 0, 0).as_bool() {
            let _ = TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }

        remove_tray_icon(hwnd);
        drop(h_mutex);
    }
}

unsafe fn apply_dwm_theme(hwnd: HWND, dark: bool) {
    let val: i32 = if dark { 1 } else { 0 };
    let _ = DwmSetWindowAttribute(
        hwnd,
        DWMWINDOWATTRIBUTE(20), // DWMWA_USE_IMMUTABLE_DARK_MODE
        &val as *const i32 as *const _,
        std::mem::size_of::<i32>() as u32,
    );
    let cap_col: u32 = if dark { 0x00221713 } else { 0x00FDF9F8 }; // BGR
    let _ = DwmSetWindowAttribute(
        hwnd,
        DWMWINDOWATTRIBUTE(35), // DWMWA_CAPTION_COLOR
        &cap_col as *const u32 as *const _,
        std::mem::size_of::<u32>() as u32,
    );
    let _ = COLORREF(cap_col);
}

unsafe fn add_tray_icon(hwnd: HWND) -> bool {
    let mut nid = NOTIFYICONDATAW::default();
    nid.cbSize = std::mem::size_of::<NOTIFYICONDATAW>() as u32;
    nid.hWnd = hwnd;
    nid.uID = 1;
    nid.uFlags = NIF_ICON | NIF_MESSAGE | NIF_TIP;
    nid.uCallbackMessage = WM_TRAY;
    let hinst = GetModuleHandleW(None).unwrap_or_default();
    nid.hIcon = LoadIconW(hinst, PCWSTR(1 as *const u16))
        .or_else(|_| LoadIconW(None, IDI_APPLICATION))
        .unwrap_or_default();
    let tip = "Leetify Stats PC V4-Rust";
    for (i, ch) in tip.encode_utf16().take(nid.szTip.len() - 1).enumerate() {
        nid.szTip[i] = ch;
    }
    Shell_NotifyIconW(NIM_ADD, &nid).as_bool()
}

unsafe fn remove_tray_icon(hwnd: HWND) {
    let mut nid = NOTIFYICONDATAW::default();
    nid.cbSize = std::mem::size_of::<NOTIFYICONDATAW>() as u32;
    nid.hWnd = hwnd;
    nid.uID = 1;
    let _ = Shell_NotifyIconW(NIM_DELETE, &nid);
}

unsafe fn show_tray_balloon(hwnd: HWND, title: &str, text: &str) {
    let mut nid = NOTIFYICONDATAW::default();
    nid.cbSize = std::mem::size_of::<NOTIFYICONDATAW>() as u32;
    nid.hWnd = hwnd;
    nid.uID = 1;
    nid.uFlags = NIF_INFO;
    nid.dwInfoFlags = NIIF_INFO;
    for (i, ch) in title.encode_utf16().take(nid.szInfoTitle.len() - 1).enumerate() {
        nid.szInfoTitle[i] = ch;
    }
    for (i, ch) in text.encode_utf16().take(nid.szInfo.len() - 1).enumerate() {
        nid.szInfo[i] = ch;
    }
    let _ = Shell_NotifyIconW(NIM_MODIFY, &nid);
}

unsafe fn layout_webviews(hwnd: HWND) {
    let mut rc = RECT::default();
    let _ = GetClientRect(hwnd, &mut rc);
    let w = (rc.right - rc.left).max(100);
    let h = (rc.bottom - rc.top).max(100);
    HOST.with(|cell| {
        if let Some(hr) = cell.borrow().as_ref() {
            let mode = hr.state.lock().unwrap().split_mode;
            if let Some(dc) = hr.dash_ctrl.as_ref() {
                let r = match mode {
                    0 => RECT { left: 0, top: 0, right: w / 2, bottom: h },
                    2 => RECT { left: 0, top: 0, right: 0, bottom: 0 },
                    _ => RECT { left: 0, top: 0, right: w, bottom: h },
                };
                let _ = dc.SetBounds(r);
                let _ = dc.SetIsVisible(mode != 2);
            }
            if let Some(lc) = hr.leetify_ctrl.as_ref() {
                let r = match mode {
                    0 => RECT { left: w / 2, top: 0, right: w, bottom: h },
                    2 => RECT { left: 0, top: 0, right: w, bottom: h },
                    _ => RECT { left: 0, top: 0, right: 0, bottom: 0 },
                };
                let _ = lc.SetBounds(r);
                let _ = lc.SetIsVisible(mode != 1);
            }
            if let Some(sc) = hr.scraper_ctrl.as_ref() {
                let _ = sc.SetBounds(RECT { left: 0, top: 0, right: 1, bottom: 1 });
                let _ = sc.SetIsVisible(false);
            }
        }
    });
}

fn init_webview2_env(hwnd: HWND, shared: SharedState, api: ApiClient, tx: Sender<UiCommand>) {
    let data_dir = shared.lock().unwrap().web_data_dir.clone();
    let _ = fs::create_dir_all(&data_dir);
    let data_dir_h = HSTRING::from(data_dir.to_string_lossy().to_string());
    let hwnd_raw = hwnd.0 as isize;

    unsafe {
        let handler = CreateCoreWebView2EnvironmentCompletedHandler::create(Box::new(move |res, env| {
            if res.is_err() {
                return Ok(());
            }
            let Some(env) = env else { return Ok(()); };
            HOST.with(|cell| {
                if let Some(hr) = cell.borrow_mut().as_mut() {
                    hr.env = Some(env.clone());
                }
            });
            create_dash_webview(HWND(hwnd_raw as *mut _), env.clone(), shared.clone(), api.clone(), tx.clone());
            create_leetify_webview(HWND(hwnd_raw as *mut _), env.clone(), shared.clone(), api.clone(), tx.clone());
            create_scraper_webview(HWND(hwnd_raw as *mut _), env, shared.clone(), tx.clone());
            Ok(())
        }));
        let _ = CreateCoreWebView2EnvironmentWithOptions(PCWSTR::null(), &data_dir_h, None, &handler);
    }
}

fn create_dash_webview(hwnd: HWND, env: ICoreWebView2Environment, shared: SharedState, api: ApiClient, tx: Sender<UiCommand>) {
    let hwnd_raw = hwnd.0 as isize;
    unsafe {
        let handler = CreateCoreWebView2ControllerCompletedHandler::create(Box::new(move |res, ctrl| {
            if res.is_err() { return Ok(()); }
            let Some(ctrl) = ctrl else { return Ok(()); };
            let Ok(wv) = ctrl.CoreWebView2() else { return Ok(()); };

            if let Ok(settings) = wv.Settings() {
                let _ = settings.SetAreDefaultScriptDialogsEnabled(false);
                let _ = settings.SetIsStatusBarEnabled(false);
            }

            // Synchronously inject prefs.json before NavigateToString so splash honors saved prefs
            let prefs_raw = shared.lock().unwrap().read_prefs_raw();
            let inject_js = format!(
                "window.__INITIAL_PREFS_JSON__ = {};",
                serde_json::to_string(&prefs_raw).unwrap_or_else(|_| "\"{}\"".to_string())
            );
            let inject_h = HSTRING::from(inject_js);
            let _ = wv.AddScriptToExecuteOnDocumentCreated(&inject_h, None);

            // Handle JS -> Rust messages
            let st_m = shared.clone();
            let api_m = api.clone();
            let tx_m = tx.clone();
            let mut token = std::mem::zeroed();
            let msg_handler = WebMessageReceivedEventHandler::create(Box::new(move |_, args| {
                let Some(args) = args else { return Ok(()); };
                let mut pw = windows::core::PWSTR::null();
                if args.TryGetWebMessageAsString(&mut pw).is_ok() && !pw.is_null() {
                    let s = pw.to_string().unwrap_or_default();
                    CoTaskMemFree(Some(pw.0 as *const _));
                    handle_dash_message(&s, st_m.clone(), api_m.clone(), hwnd_raw, tx_m.clone());
                }
                Ok(())
            }));
            let _ = wv.add_WebMessageReceived(&msg_handler, &mut token);

            // Load dashboard.html
            let dash_path = shared.lock().unwrap().app_dir.join("dashboard.html");
            let html = fs::read_to_string(&dash_path)
                .unwrap_or_else(|_| include_str!("../assets/dashboard.html").to_string());
            let html_h = HSTRING::from(html);
            let _ = wv.NavigateToString(&html_h);

            HOST.with(|cell| {
                if let Some(hr) = cell.borrow_mut().as_mut() {
                    hr.dash_ctrl = Some(ctrl);
                    hr.dash_wv = Some(wv);
                }
            });
            layout_webviews(HWND(hwnd_raw as *mut _));
            Ok(())
        }));
        let _ = env.CreateCoreWebView2Controller(hwnd, &handler);
    }
}

fn create_leetify_webview(hwnd: HWND, env: ICoreWebView2Environment, shared: SharedState, _api: ApiClient, tx: Sender<UiCommand>) {
    let hwnd_raw = hwnd.0 as isize;
    unsafe {
        let handler = CreateCoreWebView2ControllerCompletedHandler::create(Box::new(move |res, ctrl| {
            if res.is_err() { return Ok(()); }
            let Some(ctrl) = ctrl else { return Ok(()); };
            let Ok(wv) = ctrl.CoreWebView2() else { return Ok(()); };

            let mut tok1 = std::mem::zeroed();
            let st_nav = shared.clone();
            let tx_nav = tx.clone();
            let nav_handler = NavigationCompletedEventHandler::create(Box::new(move |sender, _| {
                let Some(wv2) = sender else { return Ok(()); };
                let mut pw = windows::core::PWSTR::null();
                if wv2.Source(&mut pw).is_ok() && !pw.is_null() {
                    let u = pw.to_string().unwrap_or_default();
                    CoTaskMemFree(Some(pw.0 as *const _));
                    let _ = wv2.ExecuteScript(&HSTRING::from(INNER_STATS_OBSERVER_JS), None);
                    let low = u.to_lowercase();
                    if low.contains("match-details/") {
                        send_ui(
                            hwnd_raw,
                            &tx_nav,
                            UiCommand::ExecLeetifyScript {
                                js: MATCH_TABLE_DOM_SCRAPER_JS.to_string(),
                                tag: "matchTable".to_string(),
                                sid: String::new(),
                                source_key: String::new(),
                                source_label: String::new(),
                            },
                        );
                    } else if low.contains("csst.at/profile/")
                        || low.contains("cstracker.gg/players/")
                        || low.contains("app.scope.gg/profile/")
                    {
                        let (sk, sl) = if low.contains("csst.at/") {
                            ("csstat", "csst.at")
                        } else if low.contains("cstracker.gg/") {
                            ("cstracker", "CSTracker")
                        } else {
                            ("scope", "SCOPE.GG")
                        };
                        let sid = extract_steam64_from_text(&u);
                        if !sid.is_empty() {
                            let tx_e = tx_nav.clone();
                            let sk_s = sk.to_string();
                            let sl_s = sl.to_string();
                            rt().spawn(async move {
                                tokio::time::sleep(Duration::from_millis(1400)).await;
                                send_ui(
                                    hwnd_raw,
                                    &tx_e,
                                    UiCommand::ExecLeetifyScript {
                                        js: build_external_extractor_js(&sk_s),
                                        tag: "externalProfile".to_string(),
                                        sid,
                                        source_key: sk_s,
                                        source_label: sl_s,
                                    },
                                );
                            });
                        }
                    }
                    let _ = &st_nav;
                }
                Ok(())
            }));
            let _ = wv.add_NavigationCompleted(&nav_handler, &mut tok1);

            let mut tok2 = std::mem::zeroed();
            let st_wm = shared.clone();
            let tx_wm = tx.clone();
            let wm_handler = WebMessageReceivedEventHandler::create(Box::new(move |_, args| {
                let Some(args) = args else { return Ok(()); };
                let mut pw = windows::core::PWSTR::null();
                if args.TryGetWebMessageAsString(&mut pw).is_ok() && !pw.is_null() {
                    let s = pw.to_string().unwrap_or_default();
                    CoTaskMemFree(Some(pw.0 as *const _));
                    if let Ok(v) = serde_json::from_str::<Value>(&s) {
                        if v.get("__hostEvent").and_then(|x| x.as_str()) == Some("miniProfiles") {
                            if let Some(data) = v.get("data").and_then(|x| x.as_object()) {
                                let mut updates = Vec::new();
                                {
                                    let mut st = st_wm.lock().unwrap();
                                    for (sid, rec) in data {
                                        let mut merged = st.profile_cache.get(sid).and_then(|x| x.as_object().cloned()).unwrap_or_else(|| {
                                            let mut m = serde_json::Map::new();
                                            m.insert("steam64_id".to_string(), json!(sid));
                                            m
                                        });
                                        merged.insert("scrapedRatings".to_string(), rec.clone());
                                        merged.remove("_private");
                                        let mv = Value::Object(merged);
                                        st.profile_cache.insert(sid.clone(), mv.clone());
                                        updates.push((sid.clone(), mv));
                                    }
                                    if !updates.is_empty() { st.save_disk_caches(); }
                                }
                                for (sid, prof) in updates {
                                    post_to_dash(hwnd_raw, &tx_wm, json!({ "type": "profileUpdated", "steam64": sid, "profile": prof }));
                                }
                            }
                        }
                    }
                }
                Ok(())
            }));
            let _ = wv.add_WebMessageReceived(&wm_handler, &mut tok2);

            let _ = wv.Navigate(w!("https://leetify.com/app/matches/list"));

            HOST.with(|cell| {
                if let Some(hr) = cell.borrow_mut().as_mut() {
                    hr.leetify_ctrl = Some(ctrl);
                    hr.leetify_wv = Some(wv);
                }
            });
            layout_webviews(HWND(hwnd_raw as *mut _));
            Ok(())
        }));
        let _ = env.CreateCoreWebView2Controller(hwnd, &handler);
    }
}

fn create_scraper_webview(hwnd: HWND, env: ICoreWebView2Environment, shared: SharedState, tx: Sender<UiCommand>) {
    let hwnd_raw = hwnd.0 as isize;
    unsafe {
        let handler = CreateCoreWebView2ControllerCompletedHandler::create(Box::new(move |res, ctrl| {
            if res.is_err() { return Ok(()); }
            let Some(ctrl) = ctrl else { return Ok(()); };
            let Ok(wv) = ctrl.CoreWebView2() else { return Ok(()); };
            let _ = ctrl.SetIsVisible(false);
            if let Ok(settings) = wv.Settings() {
                let _ = settings.SetAreDefaultScriptDialogsEnabled(false);
                let _ = settings.SetIsStatusBarEnabled(false);
            }

            let mut tok = std::mem::zeroed();
            let tx_nav = tx.clone();
            let nav_handler = NavigationCompletedEventHandler::create(Box::new(move |sender, _| {
                let Some(wv2) = sender else { return Ok(()); };
                let mut pw = windows::core::PWSTR::null();
                if wv2.Source(&mut pw).is_ok() && !pw.is_null() {
                    let u = pw.to_string().unwrap_or_default();
                    CoTaskMemFree(Some(pw.0 as *const _));
                    if u.to_lowercase().contains("csst.at/profile/") {
                        let sid = extract_steam64_from_text(&u);
                        if !sid.is_empty() {
                            let tx_e = tx_nav.clone();
                            rt().spawn(async move {
                                tokio::time::sleep(Duration::from_millis(2200)).await;
                                send_ui(
                                    hwnd_raw,
                                    &tx_e,
                                    UiCommand::ExecScraperScript {
                                        js: build_external_extractor_js("csstat"),
                                        sid,
                                    },
                                );
                            });
                        }
                    }
                }
                Ok(())
            }));
            let _ = wv.add_NavigationCompleted(&nav_handler, &mut tok);

            HOST.with(|cell| {
                if let Some(hr) = cell.borrow_mut().as_mut() {
                    hr.scraper_ctrl = Some(ctrl);
                    hr.scraper_wv = Some(wv);
                }
            });
            let _ = &shared;
            Ok(())
        }));
        let _ = env.CreateCoreWebView2Controller(hwnd, &handler);
    }
}

fn handle_dash_message(raw: &str, state: SharedState, api: ApiClient, hwnd_raw: isize, tx: Sender<UiCommand>) {
    let Ok(msg) = serde_json::from_str::<Value>(raw) else { return; };
    let action = msg.get("action").and_then(|v| v.as_str()).unwrap_or("");

    match action {
        "ready" => {
            let (steam64, user_name, lang, prefs_raw, auto_upd) = {
                let mut st = state.lock().unwrap();
                st.dash_ready = true;
                (
                    st.session.steam64.clone(),
                    st.session.user_name.clone(),
                    st.session.lang.clone(),
                    st.read_prefs_raw(),
                    st.session.auto_update,
                )
            };
            post_to_dash(hwnd_raw, &tx, json!({ "type": "prefsLoaded", "json": prefs_raw }));
            post_to_dash(hwnd_raw, &tx, json!({
                "type": "init",
                "steam64": steam64,
                "userName": user_name,
                "lang": lang,
                "loggedIn": !steam64.is_empty()
            }));
            post_to_dash(hwnd_raw, &tx, build_update_status_payload(&state));
            post_to_dash(hwnd_raw, &tx, build_gsi_status_payload(&state, ""));

            if !steam64.is_empty() {
                let st2 = state.clone(); let api2 = api.clone(); let tx2 = tx.clone();
                rt().spawn(async move { sync_user_async(st2, api2, hwnd_raw, tx2, false).await; });
            }
            let st3 = state.clone(); let api3 = api.clone(); let tx3 = tx.clone();
            rt().spawn(async move {
                tokio::time::sleep(Duration::from_secs(3)).await;
                let upd = check_for_updates(&st3, &api3.http, true).await;
                post_to_dash(hwnd_raw, &tx3, upd);
                let found = st3.lock().unwrap().pending_has_update;
                if found && auto_upd {
                    if apply_update(&st3, &api3.http).await.is_ok() {
                        send_ui(hwnd_raw, &tx3, UiCommand::ExitApp);
                    }
                }
            });
        }
        "loadPrefs" => {
            let p = state.lock().unwrap().read_prefs_raw();
            post_to_dash(hwnd_raw, &tx, json!({ "type": "prefsLoaded", "json": p }));
        }
        "savePrefs" => {
            if let Some(j) = msg.get("json").and_then(|v| v.as_str()) {
                state.lock().unwrap().save_prefs_raw(j);
            }
        }
        "setTheme" => {
            let theme = msg.get("theme").and_then(|v| v.as_str()).unwrap_or("dark");
            let dark = theme != "light";
            state.lock().unwrap().theme_mode = theme.to_string();
            send_ui(hwnd_raw, &tx, UiCommand::ApplyDwmTheme { dark });
        }
        "accentColorChanged" => {
            if let Some(h) = msg.get("hex").and_then(|v| v.as_str()) {
                state.lock().unwrap().accent_hex = h.to_string();
            }
        }
        "setLang" | "setLanguage" => {
            let l = if msg.get("lang").and_then(|v| v.as_str()) == Some("en") { "en" } else { "zh" };
            let mut st = state.lock().unwrap();
            st.session.lang = l.to_string();
            st.save_session();
        }
        "setAutoSync" => {
            let en = msg.get("enabled").and_then(|v| v.as_bool()).unwrap_or(true);
            let mut st = state.lock().unwrap();
            st.session.auto_sync = en;
            st.save_session();
        }
        "setSyncInterval" => {
            let m = msg.get("minutes").and_then(|v| v.as_u64()).unwrap_or(3).clamp(1, 30) as u32;
            let mut st = state.lock().unwrap();
            st.session.sync_interval_min = m;
            st.save_session();
        }
        "setAutoUpdate" => {
            let en = msg.get("enabled").and_then(|v| v.as_bool()).unwrap_or(false);
            let mut st = state.lock().unwrap();
            st.session.auto_update = en;
            st.save_session();
        }
        "setTrayPrefs" => {
            let mut st = state.lock().unwrap();
            if let Some(b) = msg.get("minimizeToTray").and_then(|v| v.as_bool()) {
                st.session.minimize_to_tray = b;
            }
            if let Some(b) = msg.get("matchNotifyEnabled").and_then(|v| v.as_bool()) {
                st.session.match_notify_enabled = b;
            }
            st.save_session();
        }
        "setApiKey" => {
            let key = msg.get("apiKey").and_then(|v| v.as_str()).unwrap_or("").trim().to_string();
            {
                let mut st = state.lock().unwrap();
                st.session.api_key = key;
                st.save_session();
            }
            let st2 = state.clone(); let api2 = api.clone(); let tx2 = tx.clone();
            rt().spawn(async move { sync_user_async(st2, api2, hwnd_raw, tx2, true).await; });
        }
        "setManualSteam64" => {
            let raw_s = msg.get("steam64").and_then(|v| v.as_str()).unwrap_or("");
            let sid = extract_steam64_from_text(raw_s);
            if !sid.is_empty() {
                {
                    let mut st = state.lock().unwrap();
                    st.session.steam64 = sid;
                    st.save_session();
                }
                let st2 = state.clone(); let api2 = api.clone(); let tx2 = tx.clone();
                rt().spawn(async move { sync_user_async(st2, api2, hwnd_raw, tx2, true).await; });
            }
        }
        "forceSync" => {
            let st2 = state.clone(); let api2 = api.clone(); let tx2 = tx.clone();
            rt().spawn(async move { sync_user_async(st2, api2, hwnd_raw, tx2, true).await; });
        }
        "openLogin" | "switchAccount" => {
            send_ui(hwnd_raw, &tx, UiCommand::SetSplitMode(2));
            send_ui(hwnd_raw, &tx, UiCommand::NavigateLeetify("https://leetify.com/app/dashboard".to_string()));
        }
        "openWeb" => {
            let url = msg.get("url").and_then(|v| v.as_str()).unwrap_or("").to_string();
            let split = msg.get("split5050").and_then(|v| v.as_bool()).unwrap_or(false);
            if !url.is_empty() {
                if split {
                    send_ui(hwnd_raw, &tx, UiCommand::SetSplitMode(0));
                    send_ui(hwnd_raw, &tx, UiCommand::NavigateLeetify(url));
                } else {
                    unsafe {
                        let _ = ShellExecuteW(None, w!("open"), &HSTRING::from(url), None, None, SW_SHOWNORMAL);
                    }
                }
            }
        }
        "openGithubRepo" => {
            unsafe { let _ = ShellExecuteW(None, w!("open"), &HSTRING::from(GITHUB_REPO_URL), None, None, SW_SHOWNORMAL); }
        }
        "openGithubReleases" => {
            let u = format!("{}/releases/tag/{}", GITHUB_REPO_URL, APP_VERSION);
            unsafe { let _ = ShellExecuteW(None, w!("open"), &HSTRING::from(u), None, None, SW_SHOWNORMAL); }
        }
        "getUpdateState" => {
            post_to_dash(hwnd_raw, &tx, build_update_status_payload(&state));
        }
        "checkUpdates" => {
            let st2 = state.clone(); let api2 = api.clone(); let tx2 = tx.clone();
            rt().spawn(async move {
                let p = check_for_updates(&st2, &api2.http, false).await;
                post_to_dash(hwnd_raw, &tx2, p);
            });
        }
        "applyUpdate" => {
            let st2 = state.clone(); let api2 = api.clone(); let tx2 = tx.clone();
            rt().spawn(async move {
                post_to_dash(hwnd_raw, &tx2, build_update_status_payload(&st2));
                match apply_update(&st2, &api2.http).await {
                    Ok(_) => send_ui(hwnd_raw, &tx2, UiCommand::ExitApp),
                    Err(e) => {
                        st2.lock().unwrap().is_applying_update = false;
                        st2.lock().unwrap().update_status_text = format!("更新失敗：{}", e);
                        post_to_dash(hwnd_raw, &tx2, build_update_status_payload(&st2));
                    }
                }
            });
        }
        "loadMatchDetails" => {
            let idx = msg.get("matchIndex").and_then(|v| v.as_u64()).unwrap_or(0) as usize;
            let st2 = state.clone(); let api2 = api.clone(); let tx2 = tx.clone();
            rt().spawn(async move { load_and_display_match(st2, api2, hwnd_raw, tx2, idx, false).await; });
        }
        "inspectPlayer" | "loadFriendMatches" => {
            let sid = extract_steam64_from_text(msg.get("steam64").and_then(|v| v.as_str()).unwrap_or(""));
            let name = msg.get("name").and_then(|v| v.as_str()).unwrap_or("").to_string();
            let force = msg.get("force").and_then(|v| v.as_bool()).unwrap_or(false);
            if !sid.is_empty() {
                let st2 = state.clone(); let api2 = api.clone(); let tx2 = tx.clone();
                rt().spawn(async move { inspect_player_async(st2, api2, hwnd_raw, tx2, sid, name, force).await; });
            }
        }
        "loadInspectorMatchDetails" => {
            let idx = msg.get("matchIndex").and_then(|v| v.as_u64()).unwrap_or(0) as usize;
            let st2 = state.clone(); let api2 = api.clone(); let tx2 = tx.clone();
            rt().spawn(async move { load_inspector_match_async(st2, api2, hwnd_raw, tx2, idx, false).await; });
        }
        "closeInspector" => {
            let mut st = state.lock().unwrap();
            st.inspector_sid.clear();
            st.inspector_name.clear();
            st.inspector_shared_only = false;
            st.active_scraper_is_inspector = false;
        }
        "exitFriendView" => {
            let payload = {
                let mut st = state.lock().unwrap();
                st.inspector_sid.clear();
                st.inspector_name.clear();
                st.active_scraper_is_inspector = false;
                st.build_data_loaded_payload()
            };
            post_to_dash(hwnd_raw, &tx, payload);
        }
        "loadFriendsSummary" => {
            let mut sids = Vec::new();
            if let Some(arr) = msg.get("steam64s").and_then(|v| v.as_array()) {
                for item in arr {
                    let s = extract_steam64_from_text(item.as_str().unwrap_or(""));
                    if !s.is_empty() && !sids.contains(&s) { sids.push(s); }
                }
            }
            let (cached_map, missing) = {
                let st = state.lock().unwrap();
                let mut cm = serde_json::Map::new();
                let mut miss = Vec::new();
                for s in &sids {
                    if let Some(p) = st.profile_cache.get(s) { cm.insert(s.clone(), p.clone()); }
                    if !profile_has_au(st.profile_cache.get(s)) { miss.push(s.clone()); }
                }
                (cm, miss)
            };
            post_to_dash(hwnd_raw, &tx, json!({ "type": "friendsSummaryLoaded", "profiles": cached_map }));
            if !missing.is_empty() {
                let st2 = state.clone(); let api2 = api.clone(); let tx2 = tx.clone();
                rt().spawn(async move {
                    for sid in missing.into_iter().take(12) {
                        if let Some(p) = api2.fetch_profile_paced(&st2, &sid, false).await {
                            post_to_dash(hwnd_raw, &tx2, json!({ "type": "profileUpdated", "steam64": sid, "profile": p }));
                        }
                    }
                });
            }
        }
        "loadOverallProfile" => {
            let raw_s = msg.get("steam64").and_then(|v| v.as_str()).unwrap_or("");
            let force = msg.get("force").and_then(|v| v.as_bool()).unwrap_or(false);
            let sid = if raw_s.is_empty() { state.lock().unwrap().session.steam64.clone() } else { raw_s.to_string() };
            if !sid.is_empty() {
                if !force {
                    if let Some(cached) = state.lock().unwrap().profile_cache.get(&sid).cloned() {
                        post_to_dash(hwnd_raw, &tx, json!({ "type": "overallProfileLoaded", "steam64": sid, "profile": cached }));
                    }
                }
                let st2 = state.clone(); let api2 = api.clone(); let tx2 = tx.clone();
                rt().spawn(async move {
                    if let Some(p) = api2.fetch_profile_paced(&st2, &sid, force).await {
                        post_to_dash(hwnd_raw, &tx2, json!({ "type": "overallProfileLoaded", "steam64": sid, "profile": p }));
                    }
                });
            }
        }
        "autoSyncExternalProfile" => {
            let sid = extract_steam64_from_text(msg.get("steam64").and_then(|v| v.as_str()).unwrap_or(""));
            let force = msg.get("force").and_then(|v| v.as_bool()).unwrap_or(false);
            if !sid.is_empty() {
                let now_ms = chrono::Utc::now().timestamp_millis();
                let should_run = {
                    let mut st = state.lock().unwrap();
                    let fresh = !force && st.ext_sync_last_attempt_ms.get(&sid).map(|t| now_ms - *t < 6 * 3600 * 1000).unwrap_or(false);
                    if fresh || st.is_auto_syncing_external {
                        false
                    } else {
                        st.is_auto_syncing_external = true;
                        st.ext_sync_last_attempt_ms.insert(sid.clone(), now_ms);
                        true
                    }
                };
                if should_run {
                    post_to_dash(hwnd_raw, &tx, json!({ "type": "externalSyncStatus", "steam64": sid, "status": "syncing", "source": "csst.at" }));
                    send_ui(hwnd_raw, &tx, UiCommand::NavigateScraper(format!("https://csst.at/profile/{}", sid)));
                }
            }
        }
        "copySharePng" => {
            let data_url = msg.get("dataUrl").and_then(|v| v.as_str()).unwrap_or("");
            match copy_png_data_url_to_clipboard(data_url) {
                Ok(_) => post_to_dash(hwnd_raw, &tx, json!({ "type": "sharePngResult", "ok": true, "text": "" })),
                Err(e) => post_to_dash(hwnd_raw, &tx, json!({ "type": "sharePngResult", "ok": false, "text": e })),
            }
        }
        "getGsiStatus" => {
            post_to_dash(hwnd_raw, &tx, build_gsi_status_payload(&state, ""));
        }
        "installGsiCfg" => {
            let pick = msg.get("pickFolder").and_then(|v| v.as_bool()).unwrap_or(false);
            let (_ok, _msg, payload) = install_cs2_gsi_config(&state, pick);
            post_to_dash(hwnd_raw, &tx, payload);
        }
        "searchGifs" => {
            let q = msg.get("query").and_then(|v| v.as_str()).unwrap_or("cs2").to_string();
            let api2 = api.clone(); let tx2 = tx.clone();
            rt().spawn(async move {
                let results = api2.search_tenor_gifs(&q).await;
                post_to_dash(hwnd_raw, &tx2, json!({ "type": "gifSearchResults", "results": results }));
            });
        }
        "resolveTenorUrl" => {
            let u = msg.get("url").and_then(|v| v.as_str()).unwrap_or("").to_string();
            let k = msg.get("kind").and_then(|v| v.as_str()).unwrap_or("gif").to_string();
            let api2 = api.clone(); let tx2 = tx.clone();
            rt().spawn(async move {
                match api2.resolve_tenor_url(&u, &k).await {
                    Ok(url) => post_to_dash(hwnd_raw, &tx2, json!({ "type": "tenorUrlResolved", "url": url, "kind": k })),
                    Err(e) => post_to_dash(hwnd_raw, &tx2, json!({ "type": "tenorUrlError", "text": e })),
                }
            });
        }
        "pickSplashMedia" => {
            let kind = msg.get("kind").and_then(|v| v.as_str()).unwrap_or("gif").to_string();
            let dlg = if kind == "mp4" {
                rfd::FileDialog::new().add_filter("Video", &["mp4", "webm", "mov", "mkv", "m4v"])
            } else {
                rfd::FileDialog::new().add_filter("GIF", &["gif"])
            };
            if let Some(src_path) = dlg.pick_file() {
                let media_dir = state.lock().unwrap().media_dir.clone();
                let _ = fs::create_dir_all(&media_dir);
                let fname = src_path.file_name().map(|s| s.to_string_lossy().to_string()).unwrap_or_else(|| "splash".to_string());
                let dst = media_dir.join(&fname);
                let _ = fs::copy(&src_path, &dst);
                let url = if kind == "gif" {
                    if let Ok(bytes) = fs::read(&dst) {
                        format!("data:image/gif;base64,{}", STANDARD.encode(bytes))
                    } else {
                        format!("file:///{}", dst.to_string_lossy().replace('\\', "/"))
                    }
                } else {
                    format!("file:///{}", dst.to_string_lossy().replace('\\', "/"))
                };
                post_to_dash(hwnd_raw, &tx, json!({ "type": "splashMediaPicked", "kind": kind, "url": url, "fileName": fname }));
            }
        }
        "previewSplashStart" | "splashDone" | "splashMediaMeta" | "previewSplashEnd" => {}
        _ => {}
    }
}

async fn sync_user_async(state: SharedState, api: ApiClient, hwnd_raw: isize, tx: Sender<UiCommand>, force: bool) {
    let sid = {
        let mut st = state.lock().unwrap();
        if st.is_syncing || st.session.steam64.is_empty() { return; }
        st.is_syncing = true;
        st.session.steam64.clone()
    };
    post_to_dash(hwnd_raw, &tx, json!({ "type": "loading", "text": "同步中..." }));

    let prev_top = state.lock().unwrap().current_matches.first().map(get_match_id).unwrap_or_default();
    if let Some(prof) = api.fetch_profile_paced(&state, &sid, force).await {
        if let Some(nm) = prof.get("name").and_then(|v| v.as_str()) {
            let mut st = state.lock().unwrap();
            st.session.user_name = nm.to_string();
            st.save_session();
        }
    }

    let (matches, _) = api.fetch_player_matches_ex(&state, &sid).await;
    if !matches.is_empty() {
        let new_top = get_match_id(&matches[0]);
        let should_notify = {
            let mut st = state.lock().unwrap();
            st.current_matches = matches;
            let brand_new = !prev_top.is_empty() && !new_top.is_empty() && prev_top != new_top && st.last_notified_top_match_id != new_top;
            if brand_new { st.last_notified_top_match_id = new_top.clone(); }
            brand_new && st.session.match_notify_enabled
        };
        load_and_display_match(state.clone(), api.clone(), hwnd_raw, tx.clone(), 0, false).await;
        if should_notify {
            let (title, body) = ("Leetify Stats PC", "New CS2 match synced!".to_string());
            send_ui(hwnd_raw, &tx, UiCommand::ShowBalloon { title: title.to_string(), text: body.clone() });
            post_to_dash(hwnd_raw, &tx, json!({ "type": "newMatchToast", "title": title, "text": body }));
        }
    } else {
        post_to_dash(hwnd_raw, &tx, json!({ "type": "error", "text": "查無此玩家的公開對局紀錄（該玩家未註冊 Leetify 或設為私人，且本機無共同對局快取）。" }));
    }
    state.lock().unwrap().is_syncing = false;
}

async fn load_and_display_match(state: SharedState, api: ApiClient, hwnd_raw: isize, tx: Sender<UiCommand>, idx: usize, force: bool) {
    let m_opt = {
        let mut st = state.lock().unwrap();
        st.active_scraper_is_inspector = false;
        if st.current_matches.is_empty() { return; }
        let safe_i = idx.min(st.current_matches.len() - 1);
        st.current_match_index = safe_i;
        Some((safe_i, st.current_matches[safe_i].clone()))
    };
    let Some((safe_i, mut m)) = m_opt else { return; };
    let mid = get_match_id(&m);
    if is_valid_uuid(&mid) && (!is_full_match_roster(&m) || force) {
        if let Some(full) = api.fetch_match_details(&state, &mid, force).await {
            let mut st = state.lock().unwrap();
            if safe_i < st.current_matches.len() { st.current_matches[safe_i] = full.clone(); }
            m = full;
        }
    }
    let payload = {
        let mut st = state.lock().unwrap();
        st.current_match_id = mid.clone();
        st.rebuild_name_to_sid_map(&m);
        st.match_official_au.clear();
        st.save_disk_caches();
        st.build_data_loaded_payload()
    };
    post_to_dash(hwnd_raw, &tx, payload);

    if is_valid_uuid(&mid) {
        send_ui(hwnd_raw, &tx, UiCommand::NavigateLeetify(format!("{}{}/overview", LEETIFY_MATCH_BASE, mid)));
    }
    // Prefetch missing match player profiles in background (paced)
    let sids = extract_match_player_steam64s(&m);
    let st2 = state.clone(); let api2 = api.clone(); let tx2 = tx.clone();
    rt().spawn(async move {
        for psid in sids {
            let need = !st2.lock().unwrap().profile_cache.contains_key(&psid);
            if need {
                if let Some(p) = api2.fetch_profile_paced(&st2, &psid, false).await {
                    post_to_dash(hwnd_raw, &tx2, json!({ "type": "profileUpdated", "steam64": psid, "profile": p }));
                }
            }
        }
    });
}

async fn inspect_player_async(state: SharedState, api: ApiClient, hwnd_raw: isize, tx: Sender<UiCommand>, sid: String, name: String, force: bool) {
    {
        let mut st = state.lock().unwrap();
        st.inspector_sid = sid.clone();
        st.inspector_name = name.clone();
        st.inspector_match_index = 0;
        st.inspector_match_au.clear();
    }
    if let Some(cp) = state.lock().unwrap().profile_cache.get(&sid).cloned() {
        post_to_dash(hwnd_raw, &tx, json!({ "type": "overallProfileLoaded", "steam64": sid, "profile": cp }));
    }
    {
        let st2 = state.clone(); let api2 = api.clone(); let tx2 = tx.clone(); let s2 = sid.clone();
        rt().spawn(async move {
            if let Some(p) = api2.fetch_profile_paced(&st2, &s2, force).await {
                post_to_dash(hwnd_raw, &tx2, json!({ "type": "overallProfileLoaded", "steam64": s2, "profile": p }));
            }
        });
    }
    post_to_dash(hwnd_raw, &tx, json!({ "type": "loading", "text": "正在載入玩家子頁面資料..." }));

    let (matches, shared_only) = api.fetch_player_matches_ex(&state, &sid).await;
    let resolved_name = if !name.is_empty() {
        name
    } else {
        state.lock().unwrap().profile_cache.get(&sid)
            .and_then(|p| p.get("name"))
            .and_then(|v| v.as_str())
            .unwrap_or("")
            .to_string()
    };

    {
        let mut st = state.lock().unwrap();
        if st.inspector_sid != sid { return; }
        st.inspector_name = resolved_name;
        st.inspector_matches = matches;
        st.inspector_shared_only = shared_only;
        st.inspector_match_index = 0;
    }

    let has_matches = !state.lock().unwrap().inspector_matches.is_empty();
    if has_matches {
        load_inspector_match_async(state, api, hwnd_raw, tx, 0, force).await;
    } else {
        let p = state.lock().unwrap().build_inspector_loaded_payload(
            true,
            "查無此玩家的公開對局紀錄（該玩家未註冊 Leetify 或設為私人，且本機無共同對局快取）。",
        );
        post_to_dash(hwnd_raw, &tx, p);
    }
}

async fn load_inspector_match_async(state: SharedState, api: ApiClient, hwnd_raw: isize, tx: Sender<UiCommand>, idx: usize, force: bool) {
    let m_opt = {
        let mut st = state.lock().unwrap();
        if st.inspector_matches.is_empty() { return; }
        let safe_i = idx.min(st.inspector_matches.len() - 1);
        st.inspector_match_index = safe_i;
        st.active_scraper_is_inspector = true;
        Some((safe_i, st.inspector_matches[safe_i].clone()))
    };
    let Some((safe_i, mut m)) = m_opt else { return; };
    let mid = get_match_id(&m);
    if is_valid_uuid(&mid) && (!is_full_match_roster(&m) || force) {
        if let Some(full) = api.fetch_match_details(&state, &mid, force).await {
            let mut st = state.lock().unwrap();
            if safe_i < st.inspector_matches.len() { st.inspector_matches[safe_i] = full.clone(); }
            m = full;
        }
    }
    let payload = {
        let mut st = state.lock().unwrap();
        st.current_match_id = mid.clone();
        st.rebuild_name_to_sid_map(&m);
        st.inspector_match_au.clear();
        st.save_disk_caches();
        st.build_inspector_loaded_payload(false, "")
    };
    post_to_dash(hwnd_raw, &tx, payload);
    if is_valid_uuid(&mid) {
        send_ui(hwnd_raw, &tx, UiCommand::NavigateLeetify(format!("{}{}/overview", LEETIFY_MATCH_BASE, mid)));
    }
}

fn process_ui_commands(hwnd: HWND) {
    let cmds: Vec<UiCommand> = HOST.with(|cell| {
        let mut out = Vec::new();
        if let Some(hr) = cell.borrow().as_ref() {
            while let Ok(c) = hr.rx.try_recv() {
                out.push(c);
            }
        }
        out
    });

    for cmd in cmds {
        match cmd {
            UiCommand::PostToDash(mut payload) => {
                HOST.with(|cell| {
                    if let Some(hr) = cell.borrow().as_ref() {
                        let is_en = hr.state.lock().unwrap().session.lang == "en";
                        if is_en {
                            if let Some(obj) = payload.as_object_mut() {
                                let tp = obj.get("type").and_then(|v| v.as_str()).unwrap_or("");
                                if matches!(tp, "error" | "loading" | "status" | "scrapeStatus" | "tenorUrlError") {
                                    if let Some(t) = obj.get("text").and_then(|v| v.as_str()) {
                                        obj.insert("text".to_string(), json!(translate_status_to_en(t)));
                                    }
                                }
                            }
                        }
                        if let Some(wv) = hr.dash_wv.as_ref() {
                            if let Ok(s) = serde_json::to_string(&payload) {
                                unsafe { let _ = wv.PostWebMessageAsString(&HSTRING::from(s)); }
                            }
                        }
                    }
                });
            }
            UiCommand::SetTitle(title) => unsafe {
                let _ = SetWindowTextW(hwnd, &HSTRING::from(title));
            },
            UiCommand::ApplyDwmTheme { dark } => unsafe {
                apply_dwm_theme(hwnd, dark);
            },
            UiCommand::SetSplitMode(mode) => {
                HOST.with(|cell| {
                    if let Some(hr) = cell.borrow().as_ref() {
                        hr.state.lock().unwrap().split_mode = mode;
                    }
                });
                unsafe { layout_webviews(hwnd); }
            }
            UiCommand::NavigateLeetify(url) => {
                HOST.with(|cell| {
                    if let Some(hr) = cell.borrow().as_ref() {
                        if let Some(wv) = hr.leetify_wv.as_ref() {
                            unsafe { let _ = wv.Navigate(&HSTRING::from(url)); }
                        }
                    }
                });
            }
            UiCommand::NavigateScraper(url) => {
                HOST.with(|cell| {
                    if let Some(hr) = cell.borrow().as_ref() {
                        if let Some(wv) = hr.scraper_wv.as_ref() {
                            unsafe { let _ = wv.Navigate(&HSTRING::from(url)); }
                        }
                    }
                });
            }
            UiCommand::ExecLeetifyScript { js, tag, sid, source_key, source_label } => {
                HOST.with(|cell| {
                    if let Some(hr) = cell.borrow().as_ref() {
                        let Some(wv) = hr.leetify_wv.clone() else { return; };
                        let st = hr.state.clone();
                        let tx = hr.tx.clone();
                        let hwnd_raw = hwnd.0 as isize;
                        unsafe {
                            let h = ExecuteScriptCompletedHandler::create(Box::new(move |res, json_str| {
                                if res.is_err() { return Ok(()); }
                                let Ok(unescaped) = serde_json::from_str::<String>(&json_str) else { return Ok(()); };
                                if let Ok(v) = serde_json::from_str::<Value>(&unescaped) {
                                    if tag == "matchTable" {
                                        if let Some(obj) = v.as_object() {
                                            if !obj.is_empty() {
                                                let for_insp = {
                                                    let mut s = st.lock().unwrap();
                                                    let target = if s.active_scraper_is_inspector { &mut s.inspector_match_au } else { &mut s.match_official_au };
                                                    for (k, val) in obj { target.insert(k.clone(), val.clone()); }
                                                    s.active_scraper_is_inspector
                                                };
                                                post_to_dash(hwnd_raw, &tx, json!({
                                                    "type": "matchAUUpdated",
                                                    "forInspector": for_insp,
                                                    "matchAU": v
                                                }));
                                            }
                                        }
                                    } else if tag == "externalProfile" {
                                        if let Some(mut obj) = v.as_object().cloned() {
                                            if !obj.get("_challenge").and_then(|x| x.as_bool()).unwrap_or(false) && !obj.is_empty() {
                                                let url = format!("https://csst.at/profile/{}", sid);
                                                let merged = st.lock().unwrap().merge_external_profile_data(&sid, &source_key, &source_label, &url, obj.clone());
                                                post_to_dash(hwnd_raw, &tx, json!({ "type": "profileUpdated", "steam64": sid, "profile": merged }));
                                                post_to_dash(hwnd_raw, &tx, json!({ "type": "overallProfileLoaded", "steam64": sid, "profile": merged }));
                                                post_to_dash(hwnd_raw, &tx, json!({ "type": "externalSyncStatus", "steam64": sid, "status": "synced", "source": source_label }));
                                                let _ = obj.clear();
                                            }
                                        }
                                    }
                                }
                                Ok(())
                            }));
                            let _ = wv.ExecuteScript(&HSTRING::from(js), &h);
                        }
                    }
                });
            }
            UiCommand::ExecScraperScript { js, sid } => {
                HOST.with(|cell| {
                    if let Some(hr) = cell.borrow().as_ref() {
                        let Some(wv) = hr.scraper_wv.clone() else { return; };
                        let st = hr.state.clone();
                        let tx = hr.tx.clone();
                        let hwnd_raw = hwnd.0 as isize;
                        unsafe {
                            let h = ExecuteScriptCompletedHandler::create(Box::new(move |res, json_str| {
                                st.lock().unwrap().is_auto_syncing_external = false;
                                if res.is_err() {
                                    post_to_dash(hwnd_raw, &tx, json!({ "type": "externalSyncStatus", "steam64": sid, "status": "manual_required", "source": "csst.at" }));
                                    return Ok(());
                                }
                                let Ok(unescaped) = serde_json::from_str::<String>(&json_str) else { return Ok(()); };
                                let Ok(v) = serde_json::from_str::<Value>(&unescaped) else { return Ok(()); };
                                let Some(obj) = v.as_object().cloned() else { return Ok(()); };
                                if obj.get("_challenge").and_then(|x| x.as_bool()).unwrap_or(false) || obj.is_empty() {
                                    post_to_dash(hwnd_raw, &tx, json!({ "type": "externalSyncStatus", "steam64": sid, "status": "manual_required", "source": "csst.at" }));
                                    return Ok(());
                                }
                                let url = format!("https://csst.at/profile/{}", sid);
                                let merged = st.lock().unwrap().merge_external_profile_data(&sid, "csstat", "csst.at", &url, obj);
                                post_to_dash(hwnd_raw, &tx, json!({ "type": "profileUpdated", "steam64": sid, "profile": merged }));
                                post_to_dash(hwnd_raw, &tx, json!({ "type": "overallProfileLoaded", "steam64": sid, "profile": merged }));
                                post_to_dash(hwnd_raw, &tx, json!({ "type": "externalSyncStatus", "steam64": sid, "status": "synced", "source": "csst.at" }));
                                Ok(())
                            }));
                            let _ = wv.ExecuteScript(&HSTRING::from(js), &h);
                        }
                    }
                });
            }
            UiCommand::RestoreFromTray => unsafe {
                let _ = ShowWindow(hwnd, SW_RESTORE);
                let _ = SetForegroundWindow(hwnd);
            },
            UiCommand::ShowBalloon { title, text } => unsafe {
                show_tray_balloon(hwnd, &title, &text);
            },
            UiCommand::ExitApp => {
                HOST.with(|cell| {
                    if let Some(hr) = cell.borrow().as_ref() {
                        hr.state.lock().unwrap().allow_real_exit = true;
                    }
                });
                unsafe { let _ = DestroyWindow(hwnd); }
            }
        }
    }
    let _ = (LEETIFY_PROFILE_BASE, get_player_sid, get_player_name);
}

unsafe extern "system" fn wnd_proc(hwnd: HWND, msg: u32, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
    match msg {
        WM_SIZE => {
            layout_webviews(hwnd);
            LRESULT(0)
        }
        WM_UI_CMD => {
            process_ui_commands(hwnd);
            LRESULT(0)
        }
        WM_TRAY => {
            let ev = (lparam.0 & 0xffff) as u32;
            if ev == WM_LBUTTONDBLCLK || ev == 0x0405 {
                let _ = ShowWindow(hwnd, SW_RESTORE);
                let _ = SetForegroundWindow(hwnd);
            } else if ev == WM_RBUTTONUP {
                let hmenu = CreatePopupMenu().unwrap_or_default();
                let is_en = HOST.with(|c| c.borrow().as_ref().map(|h| h.state.lock().unwrap().session.lang == "en").unwrap_or(false));
                let _ = AppendMenuW(hmenu, MF_STRING, TRAY_CMD_OPEN, if is_en { w!("Open Leetify Stats PC") } else { w!("開啟主視窗") });
                let _ = AppendMenuW(hmenu, MF_STRING, TRAY_CMD_SYNC, if is_en { w!("Sync Latest Matches") } else { w!("立即同步最新對局") });
                let _ = AppendMenuW(hmenu, MF_SEPARATOR, 0, PCWSTR::null());
                let _ = AppendMenuW(hmenu, MF_STRING, TRAY_CMD_EXIT, if is_en { w!("Quit App") } else { w!("完全退出程式") });
                let mut pt = windows::Win32::Foundation::POINT::default();
                let _ = GetCursorPos(&mut pt);
                let _ = SetForegroundWindow(hwnd);
                let cmd = TrackPopupMenu(hmenu, TPM_RETURNCMD | TPM_NONOTIFY, pt.x, pt.y, 0, hwnd, None).0 as usize;
                let _ = DestroyMenu(hmenu);
                if cmd == TRAY_CMD_OPEN {
                    let _ = ShowWindow(hwnd, SW_RESTORE);
                    let _ = SetForegroundWindow(hwnd);
                } else if cmd == TRAY_CMD_SYNC {
                    HOST.with(|c| {
                        if let Some(hr) = c.borrow().as_ref() {
                            let st = hr.state.clone(); let api = hr.api.clone(); let tx = hr.tx.clone();
                            let hraw = hwnd.0 as isize;
                            rt().spawn(async move { sync_user_async(st, api, hraw, tx, true).await; });
                        }
                    });
                } else if cmd == TRAY_CMD_EXIT {
                    HOST.with(|c| { if let Some(hr) = c.borrow().as_ref() { hr.state.lock().unwrap().allow_real_exit = true; } });
                    let _ = DestroyWindow(hwnd);
                }
            }
            LRESULT(0)
        }
        WM_CLOSE => {
            let hide_to_tray = HOST.with(|c| {
                if let Some(hr) = c.borrow().as_ref() {
                    let st = hr.state.lock().unwrap();
                    !st.allow_real_exit && st.session.minimize_to_tray && hr.tray_added
                } else {
                    false
                }
            });
            if hide_to_tray {
                let _ = ShowWindow(hwnd, SW_HIDE);
                let should_hint = HOST.with(|c| {
                    if let Some(hr) = c.borrow().as_ref() {
                        let mut st = hr.state.lock().unwrap();
                        if !st.tray_hint_shown { st.tray_hint_shown = true; true } else { false }
                    } else { false }
                });
                if should_hint {
                    show_tray_balloon(hwnd, "Leetify Stats PC V4-Rust", "Still running in system tray. Right-click icon to Quit.");
                }
                return LRESULT(0);
            }
            let _ = DestroyWindow(hwnd);
            LRESULT(0)
        }
        WM_DESTROY => {
            remove_tray_icon(hwnd);
            PostQuitMessage(0);
            LRESULT(0)
        }
        _ => DefWindowProcW(hwnd, msg, wparam, lparam),
    }
}
