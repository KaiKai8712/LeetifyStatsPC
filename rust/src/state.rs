use std::collections::{HashMap, HashSet};
use std::fs;
use std::path::PathBuf;
use std::sync::{Arc, Mutex};
use chrono::Utc;
use regex::Regex;
use serde::{Deserialize, Serialize};
use serde_json::{json, Map, Value};

pub const APP_VERSION: &str = "V4-Rust";
pub const GITHUB_OWNER: &str = "KaiKai8712";
pub const GITHUB_REPO: &str = "LeetifyStatsPC";
pub const GITHUB_REPO_URL: &str = "https://github.com/KaiKai8712/LeetifyStatsPC";
pub const PUBLIC_API: &str = "https://api-public.cs-prod.leetify.com";
pub const LEETIFY_MATCH_BASE: &str = "https://leetify.com/app/match-details/";
pub const LEETIFY_PROFILE_BASE: &str = "https://leetify.com/app/profile/";
pub const LEETIFY_MATCHES_URL: &str = "https://leetify.com/app/matches/list";
pub const GSI_PORT: u16 = 47321;
pub const EXT_SCHEMA_VERSION: i64 = 2;

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(default)]
pub struct SessionData {
    #[serde(rename = "steam64")]
    pub steam64: String,
    #[serde(rename = "userName")]
    pub user_name: String,
    #[serde(rename = "apiKey")]
    pub api_key: String,
    pub lang: String,
    #[serde(rename = "autoSync")]
    pub auto_sync: bool,
    #[serde(rename = "syncIntervalMin")]
    pub sync_interval_min: u32,
    #[serde(rename = "autoUpdate")]
    pub auto_update: bool,
    #[serde(rename = "minimizeToTray")]
    pub minimize_to_tray: bool,
    #[serde(rename = "matchNotifyEnabled")]
    pub match_notify_enabled: bool,
}

impl Default for SessionData {
    fn default() -> Self {
        Self {
            steam64: String::new(),
            user_name: String::new(),
            api_key: String::new(),
            lang: "zh".to_string(),
            auto_sync: true,
            sync_interval_min: 3,
            auto_update: false,
            minimize_to_tray: false,
            match_notify_enabled: true,
        }
    }
}

pub struct AppState {
    pub app_dir: PathBuf,
    pub session_path: PathBuf,
    pub prefs_path: PathBuf,
    pub profile_cache_path: PathBuf,
    pub match_cache_path: PathBuf,
    pub match_history_au_path: PathBuf,
    pub web_data_dir: PathBuf,
    pub media_dir: PathBuf,

    pub session: SessionData,
    pub captured_bearer_token: String,

    pub profile_cache: HashMap<String, Value>,
    pub match_cache: HashMap<String, Value>,
    pub match_history_au: HashMap<String, Value>,

    pub current_matches: Vec<Value>,
    pub current_match_index: usize,
    pub current_match_id: String,
    pub match_official_au: HashMap<String, Value>,
    pub current_match_name_to_sid: HashMap<String, String>,

    // Isolated Player Inspector state (never overwrites My Account)
    pub inspector_sid: String,
    pub inspector_name: String,
    pub inspector_matches: Vec<Value>,
    pub inspector_match_index: usize,
    pub inspector_shared_only: bool,
    pub inspector_match_au: HashMap<String, Value>,
    pub active_scraper_is_inspector: bool,

    pub rate_limit_until_ms: i64,
    pub ext_sync_last_attempt_ms: HashMap<String, i64>,
    pub is_syncing: bool,
    pub is_auto_syncing_external: bool,
    pub is_checking_update: bool,
    pub is_applying_update: bool,
    pub pending_has_update: bool,
    pub pending_remote_tag: String,
    pub pending_build_id: String,
    pub pending_is_hotfix: bool,
    pub pending_download_url: String,
    pub update_status_text: String,

    pub last_notified_top_match_id: String,
    pub theme_mode: String,
    pub accent_hex: String,
    pub split_mode: i32,
    pub dash_ready: bool,
    pub last_status_raw: String,
    pub gsi_running: bool,
    pub gsi_last_phase: String,
    pub gsi_post_match_scheduled: bool,
    pub gsi_last_sig: String,
    pub gsi_last_push_ms: i64,
    pub allow_real_exit: bool,
    pub tray_hint_shown: bool,
}

pub type SharedState = Arc<Mutex<AppState>>;

impl AppState {
    pub fn new(app_dir: PathBuf) -> SharedState {
        let session_path = app_dir.join("session.json");
        let prefs_path = app_dir.join("prefs.json");
        let profile_cache_path = app_dir.join("cache_profiles_v2.json");
        let match_cache_path = app_dir.join("cache_matches_v2.json");
        let match_history_au_path = app_dir.join("cache_match_au_v1.json");
        let web_data_dir = app_dir.join("WebView2Data");
        let media_dir = app_dir.join("media");

        let mut st = AppState {
            app_dir,
            session_path,
            prefs_path,
            profile_cache_path,
            match_cache_path,
            match_history_au_path,
            web_data_dir,
            media_dir,
            session: SessionData::default(),
            captured_bearer_token: String::new(),
            profile_cache: HashMap::new(),
            match_cache: HashMap::new(),
            match_history_au: HashMap::new(),
            current_matches: Vec::new(),
            current_match_index: 0,
            current_match_id: String::new(),
            match_official_au: HashMap::new(),
            current_match_name_to_sid: HashMap::new(),
            inspector_sid: String::new(),
            inspector_name: String::new(),
            inspector_matches: Vec::new(),
            inspector_match_index: 0,
            inspector_shared_only: false,
            inspector_match_au: HashMap::new(),
            active_scraper_is_inspector: false,
            rate_limit_until_ms: 0,
            ext_sync_last_attempt_ms: HashMap::new(),
            is_syncing: false,
            is_auto_syncing_external: false,
            is_checking_update: false,
            is_applying_update: false,
            pending_has_update: false,
            pending_remote_tag: String::new(),
            pending_build_id: String::new(),
            pending_is_hotfix: false,
            pending_download_url: String::new(),
            update_status_text: "尚未檢查更新".to_string(),
            last_notified_top_match_id: String::new(),
            theme_mode: "dark".to_string(),
            accent_hex: "#2962ff".to_string(),
            split_mode: 1,
            dash_ready: false,
            last_status_raw: String::new(),
            gsi_running: false,
            gsi_last_phase: String::new(),
            gsi_post_match_scheduled: false,
            gsi_last_sig: String::new(),
            gsi_last_push_ms: 0,
            allow_real_exit: false,
            tray_hint_shown: false,
        };
        st.ensure_default_prefs();
        st.load_session();
        st.load_disk_caches();
        Arc::new(Mutex::new(st))
    }

    pub fn ensure_default_prefs(&self) {
        if !self.prefs_path.exists() {
            let def = json!({
                "themeMode": "dark",
                "accent1": "#2962ff",
                "glassBg": "#0b1120",
                "textScale": 1.0,
                "numScale": 1.0,
                "smurfScale": 1.0,
                "lang": "zh",
                "autoSync": true,
                "syncIntervalMin": 3,
                "autoUpdate": false,
                "minimizeToTray": false,
                "matchNotifyEnabled": true,
                "sessionMode": "today",
                "sessionResetTs": 0,
                "savedFriends": [],
                "recentLookups": [],
                "playerNotes": {},
                "splash": { "mode": "bw", "url": "", "fileName": "", "duration": 2200 }
            });
            let _ = fs::write(&self.prefs_path, serde_json::to_string_pretty(&def).unwrap_or_default());
        }
    }

    pub fn read_prefs_raw(&self) -> String {
        fs::read_to_string(&self.prefs_path).unwrap_or_else(|_| "{}".to_string())
    }

    pub fn save_prefs_raw(&self, raw: &str) {
        let _ = fs::write(&self.prefs_path, raw);
    }

    pub fn load_session(&mut self) {
        if let Ok(raw) = fs::read_to_string(&self.session_path) {
            if let Ok(s) = serde_json::from_str::<SessionData>(&raw) {
                self.session = s;
                if self.session.sync_interval_min < 1 || self.session.sync_interval_min > 30 {
                    self.session.sync_interval_min = 3;
                }
                if self.session.lang != "en" {
                    self.session.lang = "zh".to_string();
                }
            }
        }
    }

    pub fn save_session(&self) {
        if let Ok(raw) = serde_json::to_string_pretty(&self.session) {
            let _ = fs::write(&self.session_path, raw);
        }
    }

    pub fn load_disk_caches(&mut self) {
        if let Ok(raw) = fs::read_to_string(&self.profile_cache_path) {
            if let Ok(map) = serde_json::from_str::<HashMap<String, Value>>(&raw) {
                for (k, mut v) in map {
                    sanitize_legacy_external_pollution(&mut v);
                    self.profile_cache.insert(k, v);
                }
            }
        }
        if let Ok(raw) = fs::read_to_string(&self.match_cache_path) {
            if let Ok(map) = serde_json::from_str::<HashMap<String, Value>>(&raw) {
                self.match_cache = map;
            }
        }
        if let Ok(raw) = fs::read_to_string(&self.match_history_au_path) {
            if let Ok(map) = serde_json::from_str::<HashMap<String, Value>>(&raw) {
                self.match_history_au = map;
            }
        }
    }

    pub fn save_disk_caches(&self) {
        if let Ok(s) = serde_json::to_string(&self.profile_cache) {
            let _ = fs::write(&self.profile_cache_path, s);
        }
        if let Ok(s) = serde_json::to_string(&self.match_cache) {
            let _ = fs::write(&self.match_cache_path, s);
        }
        if let Ok(s) = serde_json::to_string(&self.match_history_au) {
            let _ = fs::write(&self.match_history_au_path, s);
        }
    }

    pub fn rate_limit_remaining_sec(&self) -> i64 {
        let now = Utc::now().timestamp_millis();
        let diff = self.rate_limit_until_ms - now;
        if diff > 0 { (diff + 999) / 1000 } else { 0 }
    }

    pub fn trigger_rate_limit(&mut self, secs: i64) {
        self.rate_limit_until_ms = Utc::now().timestamp_millis() + secs * 1000;
    }

    pub fn rebuild_name_to_sid_map(&mut self, m: &Value) {
        self.current_match_name_to_sid.clear();
        if let Some(arr) = get_match_stats_array(m) {
            for p in arr {
                let sid = get_player_sid(p);
                let nm = get_player_name(p);
                if !sid.is_empty() && !nm.is_empty() {
                    self.current_match_name_to_sid.insert(nm.trim().to_lowercase(), sid);
                }
            }
        }
    }

    pub fn build_data_loaded_payload(&self) -> Value {
        let mut needed: HashSet<String> = HashSet::new();
        if !self.session.steam64.is_empty() {
            needed.insert(self.session.steam64.clone());
        }
        for (i, m) in self.current_matches.iter().enumerate() {
            if i >= 20 { break; }
            for ps in extract_match_player_steam64s(m) {
                needed.insert(ps);
            }
        }
        let mut profs = Map::new();
        for s in needed {
            if let Some(p) = self.profile_cache.get(&s) {
                profs.insert(s, p.clone());
            }
        }
        let au: Map<String, Value> = self.match_official_au.iter().map(|(k, v)| (k.clone(), v.clone())).collect();
        let hist_au: Map<String, Value> = self.match_history_au.iter().map(|(k, v)| (k.clone(), v.clone())).collect();
        let encounters = self.build_encounter_stats_map();
        json!({
            "type": "dataLoaded",
            "steam64": self.session.steam64,
            "userName": self.session.user_name,
            "lang": self.session.lang,
            "viewingFriendSteam64": "",
            "viewingFriendName": "",
            "friendMatchesSharedOnly": false,
            "matches": self.current_matches,
            "profiles": profs,
            "matchAU": au,
            "matchHistoryAU": hist_au,
            "encounters": encounters,
            "currentMatchIndex": self.current_match_index
        })
    }

    pub fn build_inspector_loaded_payload(&self, no_matches: bool, notice_text: &str) -> Value {
        let mut needed: HashSet<String> = HashSet::new();
        if !self.session.steam64.is_empty() {
            needed.insert(self.session.steam64.clone());
        }
        if !self.inspector_sid.is_empty() {
            needed.insert(self.inspector_sid.clone());
        }
        for (i, m) in self.inspector_matches.iter().enumerate() {
            if i >= 20 { break; }
            for ps in extract_match_player_steam64s(m) {
                needed.insert(ps);
            }
        }
        let mut profs = Map::new();
        for s in needed {
            if let Some(p) = self.profile_cache.get(&s) {
                profs.insert(s, p.clone());
            }
        }
        let au: Map<String, Value> = self.inspector_match_au.iter().map(|(k, v)| (k.clone(), v.clone())).collect();
        let hist_au: Map<String, Value> = self.match_history_au.iter().map(|(k, v)| (k.clone(), v.clone())).collect();
        json!({
            "type": "inspectorLoaded",
            "steam64": self.inspector_sid,
            "userName": self.inspector_name,
            "matches": self.inspector_matches,
            "profiles": profs,
            "matchAU": au,
            "matchHistoryAU": hist_au,
            "sharedOnly": self.inspector_shared_only,
            "noMatches": no_matches,
            "noticeText": notice_text,
            "currentMatchIndex": self.inspector_match_index
        })
    }

    pub fn build_encounter_stats_map(&self) -> Value {
        let focus_sid = if self.active_scraper_is_inspector {
            &self.inspector_sid
        } else {
            &self.session.steam64
        };
        if focus_sid.is_empty() {
            return json!({});
        }
        // (allyM, allyW, enemyM, enemyW)
        let mut stats: HashMap<String, (i32, i32, i32, i32)> = HashMap::new();
        for (mid, m) in &self.match_cache {
            if mid == &self.current_match_id {
                continue;
            }
            let Some(arr) = get_match_stats_array(m) else { continue; };
            let mut my_team = 0i64;
            for p in arr {
                if get_player_sid(p).eq_ignore_ascii_case(focus_sid) {
                    my_team = get_player_team(p);
                    break;
                }
            }
            if my_team == 0 {
                continue;
            }
            let won = did_team_win(m, my_team);
            for p in arr {
                let psid = get_player_sid(p);
                if psid.is_empty() || psid.eq_ignore_ascii_case(focus_sid) {
                    continue;
                }
                let pt = get_player_team(p);
                let e = stats.entry(psid).or_insert((0, 0, 0, 0));
                if pt == my_team {
                    e.0 += 1;
                    if won == Some(true) { e.1 += 1; }
                } else {
                    e.2 += 1;
                    if won == Some(true) { e.3 += 1; }
                }
            }
        }
        let mut out = Map::new();
        for (sid, (am, aw, em, ew)) in stats {
            out.insert(sid, json!({
                "allyM": am, "allyW": aw, "enemyM": em, "enemyW": ew
            }));
        }
        Value::Object(out)
    }

    pub fn merge_external_profile_data(
        &mut self,
        sid: &str,
        source_key: &str,
        source_label: &str,
        cur_url: &str,
        mut ext: Map<String, Value>,
    ) -> Value {
        let sub_ct = ext.remove("sub_cstracker").and_then(|v| v.as_object().cloned());
        let sub_sc = ext.remove("sub_scope").and_then(|v| v.as_object().cloned());
        let now_iso = Utc::now().to_rfc3339();

        ext.insert("v".to_string(), json!(EXT_SCHEMA_VERSION));
        ext.insert("source".to_string(), json!(source_label));
        ext.insert("url".to_string(), json!(cur_url));
        ext.insert("fetchedAt".to_string(), json!(now_iso));

        let mut merged = self
            .profile_cache
            .get(sid)
            .and_then(|v| v.as_object().cloned())
            .unwrap_or_else(|| {
                let mut m = Map::new();
                m.insert("steam64_id".to_string(), json!(sid));
                m
            });

        let mut ext_map = merged
            .get("extSources")
            .and_then(|v| v.as_object().cloned())
            .unwrap_or_default();

        ext_map.insert(source_key.to_string(), Value::Object(ext.clone()));

        if let Some(mut ct) = sub_ct {
            let replace_ct = ext_map
                .get("cstracker")
                .and_then(|v| v.as_object())
                .map(|p| p.get("v").and_then(|x| x.as_i64()).unwrap_or(0) < EXT_SCHEMA_VERSION || get_str_opt(p, "via") == "csst.at")
                .unwrap_or(true);
            if replace_ct && !ct.is_empty() {
                ct.insert("v".to_string(), json!(EXT_SCHEMA_VERSION));
                ct.insert("source".to_string(), json!("CSTracker"));
                ct.insert("via".to_string(), json!("csst.at"));
                ct.insert("fetchedAt".to_string(), json!(now_iso));
                ext_map.insert("cstracker".to_string(), Value::Object(ct));
            }
        }
        if let Some(mut sc) = sub_sc {
            let replace_sc = ext_map
                .get("scope")
                .and_then(|v| v.as_object())
                .map(|p| p.get("v").and_then(|x| x.as_i64()).unwrap_or(0) < EXT_SCHEMA_VERSION || get_str_opt(p, "via") == "csst.at")
                .unwrap_or(true);
            if replace_sc && !sc.is_empty() {
                sc.insert("v".to_string(), json!(EXT_SCHEMA_VERSION));
                sc.insert("source".to_string(), json!("SCOPE.GG"));
                sc.insert("via".to_string(), json!("csst.at"));
                sc.insert("fetchedAt".to_string(), json!(now_iso));
                ext_map.insert("scope".to_string(), Value::Object(sc));
            }
        }
        merged.insert("extSources".to_string(), Value::Object(ext_map));

        if get_str_opt(&merged, "name").is_empty() {
            if let Some(n) = ext.get("name").and_then(|v| v.as_str()) {
                merged.insert("name".to_string(), json!(n));
            }
        }
        if get_str_opt(&merged, "avatar").is_empty() {
            if let Some(a) = ext.get("avatar").and_then(|v| v.as_str()) {
                merged.insert("avatar".to_string(), json!(a));
            }
        }
        if ext.get("banned").and_then(|v| v.as_bool()).unwrap_or(false) {
            let mut bans = merged
                .get("bans")
                .and_then(|v| v.as_array().cloned())
                .unwrap_or_default();
            let exists = bans.iter().any(|b| {
                b.as_object()
                    .and_then(|o| o.get("platform"))
                    .and_then(|p| p.as_str())
                    .map(|p| p.eq_ignore_ascii_case(source_label))
                    .unwrap_or(false)
            });
            if !exists {
                bans.push(json!({ "platform": source_label, "ban_type": "Ban" }));
                merged.insert("bans".to_string(), Value::Array(bans));
            }
        }
        merged.remove("_private");
        let val = Value::Object(merged);
        self.profile_cache.insert(sid.to_string(), val.clone());
        self.save_disk_caches();
        val
    }
}

pub fn get_str_opt(map: &Map<String, Value>, key: &str) -> String {
    map.get(key)
        .and_then(|v| v.as_str())
        .unwrap_or("")
        .to_string()
}

pub fn extract_steam64_from_text(text: &str) -> String {
    if text.is_empty() {
        return String::new();
    }
    if let Ok(re) = Regex::new(r"7656119\d{10}") {
        if let Some(m) = re.find(text) {
            return m.as_str().to_string();
        }
    }
    if let Ok(re_scope) = Regex::new(r"(?i)app\.scope\.gg/profile/(\d{5,10})") {
        if let Some(cap) = re_scope.captures(text) {
            if let Ok(acc_id) = cap[1].parse::<i64>() {
                if acc_id > 0 {
                    return (76561197960265728_i64 + acc_id).to_string();
                }
            }
        }
    }
    String::new()
}

pub fn is_valid_uuid(s: &str) -> bool {
    Regex::new(r"(?i)^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$")
        .map(|re| re.is_match(s.trim()))
        .unwrap_or(false)
}

pub fn get_match_id(m: &Value) -> String {
    let Some(obj) = m.as_object() else { return String::new(); };
    for k in ["id", "match_id", "gameId", "matchId"] {
        if let Some(s) = obj.get(k).and_then(|v| v.as_str()) {
            if !s.is_empty() { return s.to_string(); }
        }
    }
    String::new()
}

pub fn get_match_stats_array(m: &Value) -> Option<&Vec<Value>> {
    let obj = m.as_object()?;
    for k in ["stats", "player_stats", "playerStats", "players"] {
        if let Some(arr) = obj.get(k).and_then(|v| v.as_array()) {
            return Some(arr);
        }
    }
    None
}

pub fn get_player_sid(p: &Value) -> String {
    let Some(obj) = p.as_object() else { return String::new(); };
    for k in ["steam64_id", "steam64Id", "steam_id", "id"] {
        if let Some(s) = obj.get(k).and_then(|v| v.as_str()) {
            if !s.is_empty() { return s.to_string(); }
        }
    }
    String::new()
}

pub fn get_player_name(p: &Value) -> String {
    let Some(obj) = p.as_object() else { return String::new(); };
    for k in ["name", "username", "steam_name"] {
        if let Some(s) = obj.get(k).and_then(|v| v.as_str()) {
            if !s.is_empty() { return s.to_string(); }
        }
    }
    String::new()
}

pub fn get_player_team(p: &Value) -> i64 {
    let Some(obj) = p.as_object() else { return 0; };
    for k in ["initial_team_number", "team_number", "initialTeamNumber", "teamNumber"] {
        if let Some(n) = obj.get(k).and_then(|v| v.as_i64()) {
            if n > 0 { return n; }
        }
    }
    0
}

pub fn is_full_match_roster(m: &Value) -> bool {
    let Some(arr) = get_match_stats_array(m) else { return false; };
    if arr.len() >= 6 { return true; }
    let mut teams = HashSet::new();
    for p in arr {
        let t = get_player_team(p);
        if t > 0 { teams.insert(t); }
    }
    teams.len() >= 2
}

pub fn extract_match_player_steam64s(m: &Value) -> Vec<String> {
    let mut out = Vec::new();
    let mut seen = HashSet::new();
    if let Some(arr) = get_match_stats_array(m) {
        for p in arr {
            let sid = get_player_sid(p);
            if !sid.is_empty() && seen.insert(sid.clone()) {
                out.push(sid);
            }
        }
    }
    out
}

pub fn did_team_win(m: &Value, my_team: i64) -> Option<bool> {
    let obj = m.as_object()?;
    let scores = obj.get("team_scores").or_else(|| obj.get("teamScores"))?.as_array()?;
    let mut my_s = None;
    let mut en_s = None;
    for ts in scores {
        let o = ts.as_object()?;
        let tn = o.get("team_number").or_else(|| o.get("teamNumber")).and_then(|v| v.as_i64()).unwrap_or(0);
        let sc = o.get("score").and_then(|v| v.as_i64()).unwrap_or(0);
        if tn == my_team { my_s = Some(sc); }
        else if tn > 0 { en_s = Some(sc); }
    }
    match (my_s, en_s) {
        (Some(a), Some(b)) if a != b => Some(a > b),
        _ => None,
    }
}

pub fn profile_has_au(prof: Option<&Value>) -> bool {
    let Some(obj) = prof.and_then(|v| v.as_object()) else { return false; };
    for k in ["scrapedRatings", "recentGameRatings", "recent_game_ratings", "rating", "ratings"] {
        if let Some(sub) = obj.get(k).and_then(|v| v.as_object()) {
            let aim = sub.get("aim").or_else(|| sub.get("aim_rating")).and_then(|v| v.as_f64()).unwrap_or(0.0);
            let util = sub.get("utility").or_else(|| sub.get("utility_rating")).and_then(|v| v.as_f64()).unwrap_or(0.0);
            if aim > 0.0 || util > 0.0 {
                return true;
            }
        }
    }
    false
}

pub fn sanitize_legacy_external_pollution(prof: &mut Value) {
    let Some(obj) = prof.as_object_mut() else { return; };
    let mut had_legacy = false;
    if let Some(ext_map) = obj.get_mut("extSources").and_then(|v| v.as_object_mut()) {
        let stale: Vec<String> = ext_map
            .iter()
            .filter(|(_, v)| v.as_object().and_then(|o| o.get("v")).and_then(|x| x.as_i64()).unwrap_or(0) < EXT_SCHEMA_VERSION)
            .map(|(k, _)| k.clone())
            .collect();
        if !stale.is_empty() {
            had_legacy = true;
            for k in stale { ext_map.remove(&k); }
        }
        if ext_map.is_empty() {
            obj.remove("extSources");
        }
    }
    if had_legacy {
        let confirmed_10 = obj
            .get("recent_matches")
            .and_then(|v| v.as_array())
            .map(|arr| {
                arr.iter().any(|rm| {
                    rm.as_object()
                        .map(|o| {
                            let ds = get_str_opt(o, "data_source").to_lowercase();
                            let sl = o.get("skill_level").and_then(|v| v.as_i64()).unwrap_or(0);
                            ds.contains("faceit") && sl == 10
                        })
                        .unwrap_or(false)
                })
            })
            .unwrap_or(false);
        if !confirmed_10 {
            if let Some(ranks) = obj.get_mut("ranks").and_then(|v| v.as_object_mut()) {
                let fc = ranks.get("faceit").and_then(|v| v.as_i64()).unwrap_or(0);
                let elo = ranks.get("faceit_elo").and_then(|v| v.as_i64()).unwrap_or(0);
                if fc == 10 && elo <= 0 {
                    ranks.remove("faceit");
                }
            }
        }
    }
}
