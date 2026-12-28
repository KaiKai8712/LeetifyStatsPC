use std::sync::Arc;
use std::time::{Duration, Instant};
use regex::Regex;
use reqwest::Client;
use serde_json::{json, Value};
use tokio::sync::Mutex as AsyncMutex;
use crate::state::{is_full_match_roster, SharedState, PUBLIC_API};

#[derive(Clone)]
pub struct ApiClient {
    pub http: Client,
    pub pub_pace: Arc<AsyncMutex<Instant>>,
}

impl ApiClient {
    pub fn new() -> Self {
        let http = Client::builder()
            .user_agent("LeetifyStatsPC-Rust/4.0")
            .timeout(Duration::from_secs(18))
            .build()
            .unwrap_or_else(|_| Client::new());
        Self {
            http,
            pub_pace: Arc::new(AsyncMutex::new(Instant::now() - Duration::from_secs(10))),
        }
    }

    pub async fn get_public_paced(&self, state: &SharedState, url: &str) -> Result<String, String> {
        let api_key = {
            let st = state.lock().unwrap();
            if st.rate_limit_remaining_sec() > 0 {
                return Err("RATE_LIMITED".to_string());
            }
            st.session.api_key.clone()
        };

        {
            let mut last = self.pub_pace.lock().await;
            let elapsed = last.elapsed();
            if elapsed < Duration::from_millis(650) {
                tokio::time::sleep(Duration::from_millis(650) - elapsed).await;
            }
            *last = Instant::now();
        }

        let mut req = self.http.get(url);
        if !api_key.trim().is_empty() {
            req = req.header("_leetify_key", api_key.trim());
        }
        let resp = req.send().await.map_err(|e| e.to_string())?;
        if resp.status().as_u16() == 429 {
            state.lock().unwrap().trigger_rate_limit(60);
            return Err("HTTP 429 Rate Limited".to_string());
        }
        if !resp.status().is_success() {
            return Err(format!("HTTP {}", resp.status().as_u16()));
        }
        resp.text().await.map_err(|e| e.to_string())
    }

    pub async fn fetch_profile_paced(&self, state: &SharedState, sid: &str, force: bool) -> Option<Value> {
        if sid.is_empty() { return None; }
        if !force {
            let st = state.lock().unwrap();
            if let Some(p) = st.profile_cache.get(sid) {
                return Some(p.clone());
            }
        }
        let url = format!("{}/v3/profile?steam64_id={}", PUBLIC_API, urlencoding::encode(sid));
        let body = self.get_public_paced(state, &url).await.ok()?;
        let parsed: Value = serde_json::from_str(&body).ok()?;
        if parsed.is_object() {
            let mut st = state.lock().unwrap();
            let mut merged = st.profile_cache.get(sid).and_then(|v| v.as_object().cloned()).unwrap_or_default();
            if let Some(new_obj) = parsed.as_object() {
                for (k, v) in new_obj {
                    if k != "extSources" {
                        merged.insert(k.clone(), v.clone());
                    }
                }
            }
            merged.remove("_private");
            let val = Value::Object(merged);
            st.profile_cache.insert(sid.to_string(), val.clone());
            st.save_disk_caches();
            return Some(val);
        }
        None
    }

    pub async fn fetch_match_details(&self, state: &SharedState, mid: &str, force: bool) -> Option<Value> {
        if mid.is_empty() { return None; }
        if !force {
            let st = state.lock().unwrap();
            if let Some(m) = st.match_cache.get(mid) {
                if is_full_match_roster(m) {
                    return Some(m.clone());
                }
            }
        }
        let url = format!("{}/v2/matches/{}", PUBLIC_API, urlencoding::encode(mid));
        let body = self.get_public_paced(state, &url).await.ok()?;
        let parsed: Value = serde_json::from_str(&body).ok()?;
        if parsed.is_object() {
            let mut st = state.lock().unwrap();
            st.match_cache.insert(mid.to_string(), parsed.clone());
            st.save_disk_caches();
            return Some(parsed);
        }
        None
    }

    /// Returns (matches, shared_local_only)
    pub async fn fetch_player_matches_ex(&self, state: &SharedState, sid: &str) -> (Vec<Value>, bool) {
        let url = format!("{}/v3/profile/matches?steam64_id={}", PUBLIC_API, urlencoding::encode(sid));
        if let Ok(body) = self.get_public_paced(state, &url).await {
            if let Ok(v) = serde_json::from_str::<Value>(&body) {
                if let Some(arr) = v.as_array() {
                    if !arr.is_empty() {
                        return (arr.clone(), false);
                    }
                } else if let Some(arr) = v.get("matches").or_else(|| v.get("games")).and_then(|x| x.as_array()) {
                    if !arr.is_empty() {
                        return (arr.clone(), false);
                    }
                }
            }
        }

        // Local shared cached matches fallback
        let mut shared = Vec::new();
        let st = state.lock().unwrap();
        let mut seen = std::collections::HashSet::new();
        for m in st.current_matches.iter().chain(st.match_cache.values()) {
            let id = crate::state::get_match_id(m);
            if id.is_empty() || seen.contains(&id) { continue; }
            let players = crate::state::extract_match_player_steam64s(m);
            if players.iter().any(|p| p.eq_ignore_ascii_case(sid)) {
                seen.insert(id);
                shared.push(m.clone());
            }
        }
        let shared_flag = !shared.is_empty();
        (shared, shared_flag)
    }

    pub async fn search_tenor_gifs(&self, query: &str) -> Vec<Value> {
        let q = if query.trim().is_empty() { "counter strike 2" } else { query.trim() };
        let url = format!(
            "https://tenor.googleapis.com/v2/search?q={}&key=LIVDSRZULELA&client_key=leetifystats&limit=12&media_filter=gif,tinygif",
            urlencoding::encode(q)
        );
        if let Ok(resp) = self.http.get(&url).send().await {
            if resp.status().is_success() {
                if let Ok(v) = resp.json::<Value>().await {
                    if let Some(results) = v.get("results").and_then(|x| x.as_array()) {
                        let mut out = Vec::new();
                        for item in results {
                            let mf = item.get("media_formats");
                            let gif_url = mf.and_then(|m| m.get("gif")).and_then(|g| g.get("url")).and_then(|u| u.as_str()).unwrap_or("");
                            let thumb_url = mf.and_then(|m| m.get("tinygif")).and_then(|g| g.get("url")).and_then(|u| u.as_str()).unwrap_or(gif_url);
                            let title = item.get("content_description").and_then(|s| s.as_str()).unwrap_or("GIF");
                            if !gif_url.is_empty() {
                                out.push(json!({ "url": gif_url, "thumb": thumb_url, "title": title }));
                            }
                        }
                        if !out.is_empty() { return out; }
                    }
                }
            }
        }
        // HTML fallback
        let html_url = format!("https://tenor.com/search/{}-gifs", urlencoding::encode(&q.replace(' ', "-")));
        let mut out = Vec::new();
        if let Ok(resp) = self.http.get(&html_url).send().await {
            if let Ok(body) = resp.text().await {
                if let Ok(re) = Regex::new(r#"https://media\.tenor\.com/[^"'\\\s<>]+\.gif"#) {
                    let mut seen = std::collections::HashSet::new();
                    for m in re.find_iter(&body) {
                        let u = m.as_str().to_string();
                        if seen.insert(u.clone()) {
                            out.push(json!({ "url": u, "thumb": u, "title": q }));
                            if out.len() >= 12 { break; }
                        }
                    }
                }
            }
        }
        out
    }

    pub async fn resolve_tenor_url(&self, raw_url: &str, kind: &str) -> Result<String, String> {
        let u = raw_url.trim();
        if u.is_empty() { return Err("網址不可為空".to_string()); }
        let low = u.to_lowercase();
        if low.ends_with(".mp4") || low.ends_with(".webm") || low.ends_with(".gif") {
            return Ok(u.to_string());
        }
        let body = self.http.get(u).send().await.map_err(|e| format!("解析 Tenor 連結失敗：{}", e))?.text().await.map_err(|e| e.to_string())?;
        let patterns = if kind == "mp4" {
            vec![r#"https://media\.tenor\.com/[^"'\\\s<>]+\.mp4"#, r#"https://media1\.tenor\.com/[^"'\\\s<>]+\.mp4"#, r#"https://media\.tenor\.com/[^"'\\\s<>]+\.gif"#]
        } else {
            vec![r#"https://media\.tenor\.com/[^"'\\\s<>]+\.gif"#, r#"https://media1\.tenor\.com/[^"'\\\s<>]+\.gif"#, r#"https://media\.tenor\.com/[^"'\\\s<>]+\.mp4"#]
        };
        for pat in patterns {
            if let Ok(re) = Regex::new(pat) {
                if let Some(m) = re.find(&body) {
                    return Ok(m.as_str().to_string());
                }
            }
        }
        Err("在此 Tenor 連結中找不到可播放的 GIF 或 MP4 直連網址".to_string())
    }
}

pub fn translate_status_to_en(text: &str) -> String {
    if text.is_empty() { return String::new(); }
    let mut s = text.to_string();
    let pairs = [
        ("已成功安裝 CS2 GSI 設定檔！重開 CS2 後即自動啟用即時比分與完賽同步。", "CS2 GSI config installed! Restart CS2 to enable live scores & auto post-match sync."),
        ("安裝 CS2 GSI 設定檔失敗：", "Failed to install CS2 GSI config: "),
        ("已取消選擇 CS2 cfg 資料夾", "CS2 cfg folder selection cancelled."),
        ("已複製戰績分享圖卡 PNG 至剪貼簿", "Copied share PNG card to clipboard"),
        ("複製圖卡失敗：", "Failed to copy share PNG: "),
        ("正在載入玩家子頁面資料...", "Loading player inspector data..."),
        ("已載入玩家子頁面：", "Loaded player inspector: "),
        ("讀取玩家對局失敗：", "Failed to load player matches: "),
        ("已從 csst.at 匯入玩家補充資訊", "Imported extra player info from csst.at"),
        ("已從 CSTracker 匯入玩家補充資訊", "Imported extra player info from CSTracker"),
        ("已從 SCOPE.GG 匯入玩家補充資訊", "Imported extra player info from SCOPE.GG"),
        ("正在檢查 GitHub 最新 Release...", "Checking latest GitHub Release..."),
        ("正在檢查 GitHub 更新...", "Checking GitHub for updates..."),
        ("檢查更新失敗：", "Update check failed: "),
        ("檢查更新失敗", "Update check failed"),
        ("正在從 GitHub Release 解析並下載最新套件（無需系統管理員或 Git）...", "Downloading latest package from GitHub Release (no Admin or Git needed)..."),
        ("正在從 GitHub 下載更新套件...", "Downloading update package from GitHub..."),
        ("同步失敗：", "Sync failed: "),
        ("同步中...", "Syncing..."),
        ("讀取中...", "Loading..."),
        ("查無此玩家的公開對局紀錄（該玩家未註冊 Leetify 或設為私人，且本機無共同對局快取）。", "No public matches found for this player (private/unregistered on Leetify, and no shared local cache)."),
        (" 熱修更新", " Hotfix"),
    ];
    for (zh, en) in pairs {
        if s.contains(zh) {
            s = s.replace(zh, en);
        }
    }
    s
}
