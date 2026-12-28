use std::fs;
use std::path::{Path, PathBuf};
use chrono::Utc;
use regex::Regex;
use serde_json::{json, Value};
use tokio::io::{AsyncReadExt, AsyncWriteExt};
use tokio::net::{TcpListener, TcpStream};
use winreg::enums::{HKEY_CURRENT_USER, HKEY_LOCAL_MACHINE};
use winreg::RegKey;
use crate::state::{SharedState, GSI_PORT};

pub const GSI_CFG_NAME: &str = "gamestate_integration_leetifystats.cfg";

pub fn detect_cs2_cfg_dir() -> Option<PathBuf> {
    let mut steam_roots: Vec<PathBuf> = Vec::new();
    if let Ok(hkcu) = RegKey::predef(HKEY_CURRENT_USER).open_subkey("Software\\Valve\\Steam") {
        if let Ok(p) = hkcu.get_value::<String, _>("SteamPath") {
            steam_roots.push(PathBuf::from(p));
        }
    }
    if let Ok(hklm) = RegKey::predef(HKEY_LOCAL_MACHINE).open_subkey("SOFTWARE\\WOW6432Node\\Valve\\Steam") {
        if let Ok(p) = hklm.get_value::<String, _>("InstallPath") {
            steam_roots.push(PathBuf::from(p));
        }
    }
    let mut libraries: Vec<PathBuf> = Vec::new();
    for root in steam_roots {
        libraries.push(root.clone());
        let vdf = root.join("steamapps").join("libraryfolders.vdf");
        if let Ok(txt) = fs::read_to_string(&vdf) {
            if let Ok(re) = Regex::new(r#""path"\s+"([^"]+)""#) {
                for cap in re.captures_iter(&txt) {
                    let lib = cap[1].replace("\\\\", "\\");
                    libraries.push(PathBuf::from(lib));
                }
            }
        }
    }
    for lib in libraries {
        let cfg = lib
            .join("steamapps")
            .join("common")
            .join("Counter-Strike Global Offensive")
            .join("game")
            .join("csgo")
            .join("cfg");
        if cfg.exists() {
            return Some(cfg);
        }
    }
    None
}

pub fn build_gsi_status_payload(state: &SharedState, message: &str) -> Value {
    let cfg_dir = detect_cs2_cfg_dir();
    let installed = cfg_dir
        .as_ref()
        .map(|d| d.join(GSI_CFG_NAME).exists())
        .unwrap_or(false);
    let running = state.lock().unwrap().gsi_running;
    json!({
        "type": "gsiStatus",
        "running": running,
        "port": GSI_PORT,
        "installed": installed,
        "cfgPath": cfg_dir.map(|d| d.to_string_lossy().to_string()).unwrap_or_default(),
        "message": message
    })
}

pub fn install_cs2_gsi_config(state: &SharedState, force_pick: bool) -> (bool, String, Value) {
    let target_dir = if force_pick {
        rfd::FileDialog::new()
            .set_title("Select CS2 game\\csgo\\cfg folder")
            .pick_folder()
    } else {
        detect_cs2_cfg_dir().or_else(|| {
            rfd::FileDialog::new()
                .set_title("Select CS2 game\\csgo\\cfg folder")
                .pick_folder()
        })
    };
    let Some(dir) = target_dir else {
        let msg = "已取消選擇 CS2 cfg 資料夾".to_string();
        return (false, msg.clone(), build_gsi_status_payload(state, &msg));
    };
    let cfg_file = dir.join(GSI_CFG_NAME);
    let content = format!(
        "\"LeetifyStatsPC GSI\"\n{{\n    \"uri\" \"http://127.0.0.1:{}/\"\n    \"timeout\" \"5.0\"\n    \"buffer\" \"0.1\"\n    \"throttle\" \"0.3\"\n    \"heartbeat\" \"10.0\"\n    \"data\"\n    {{\n        \"provider\" \"1\"\n        \"map\" \"1\"\n        \"round\" \"1\"\n        \"player_id\" \"1\"\n        \"player_state\" \"1\"\n        \"player_match_stats\" \"1\"\n    }}\n}}\n",
        GSI_PORT
    );
    match fs::write(Path::new(&cfg_file), content) {
        Ok(_) => {
            let msg = "已成功安裝 CS2 GSI 設定檔！重開 CS2 後即自動啟用即時比分與完賽同步。".to_string();
            (true, msg.clone(), build_gsi_status_payload(state, &msg))
        }
        Err(e) => {
            let msg = format!("安裝 CS2 GSI 設定檔失敗：{}", e);
            (false, msg.clone(), build_gsi_status_payload(state, &msg))
        }
    }
}

pub fn spawn_gsi_listener<F, S>(state: SharedState, post_json: F, trigger_sync: S)
where
    F: Fn(Value) + Send + Sync + 'static,
    S: Fn() + Send + Sync + 'static,
{
    let post = std::sync::Arc::new(post_json);
    let sync = std::sync::Arc::new(trigger_sync);
    tokio::spawn(async move {
        let listener = match TcpListener::bind(("127.0.0.1", GSI_PORT)).await {
            Ok(l) => l,
            Err(_) => {
                state.lock().unwrap().gsi_running = false;
                return;
            }
        };
        state.lock().unwrap().gsi_running = true;
        loop {
            match listener.accept().await {
                Ok((stream, _)) => {
                    let st = state.clone();
                    let p = post.clone();
                    let sy = sync.clone();
                    tokio::spawn(async move {
                        let _ = handle_gsi_client(stream, st, p, sy).await;
                    });
                }
                Err(_) => tokio::time::sleep(std::time::Duration::from_millis(300)).await,
            }
        }
    });
}

async fn handle_gsi_client<F, S>(
    mut stream: TcpStream,
    state: SharedState,
    post_json: std::sync::Arc<F>,
    trigger_sync: std::sync::Arc<S>,
) -> std::io::Result<()>
where
    F: Fn(Value) + Send + Sync + 'static,
    S: Fn() + Send + Sync + 'static,
{
    let mut buf = Vec::with_capacity(8192);
    let mut tmp = [0u8; 4096];
    let header_end;
    loop {
        let n = stream.read(&mut tmp).await?;
        if n == 0 { return Ok(()); }
        buf.extend_from_slice(&tmp[..n]);
        if let Some(pos) = buf.windows(4).position(|w| w == b"\r\n\r\n") {
            header_end = pos;
            break;
        }
        if buf.len() > 32768 { return Ok(()); }
    }
    let header_str = String::from_utf8_lossy(&buf[..header_end]).to_string();
    let mut content_length = 0usize;
    let mut expect_continue = false;
    for line in header_str.lines() {
        let low = line.to_lowercase();
        if let Some(rest) = low.strip_prefix("content-length:") {
            content_length = rest.trim().parse::<usize>().unwrap_or(0);
        } else if low.contains("expect:") && low.contains("100-continue") {
            expect_continue = true;
        }
    }
    if expect_continue {
        let _ = stream.write_all(b"HTTP/1.1 100 Continue\r\n\r\n").await;
    }
    let body_start = header_end + 4;
    while buf.len() - body_start < content_length && content_length <= 262144 {
        let n = stream.read(&mut tmp).await?;
        if n == 0 { break; }
        buf.extend_from_slice(&tmp[..n]);
    }
    let _ = stream.write_all(b"HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nOK").await;
    if content_length == 0 || buf.len() <= body_start { return Ok(()); }
    let body_end = (body_start + content_length).min(buf.len());
    let body = String::from_utf8_lossy(&buf[body_start..body_end]);
    let Ok(v) = serde_json::from_str::<Value>(&body) else { return Ok(()); };

    let map = v.get("map").and_then(|x| x.as_object());
    let map_name = map.and_then(|m| m.get("name")).and_then(|x| x.as_str()).unwrap_or("").to_string();
    let phase = map.and_then(|m| m.get("phase")).and_then(|x| x.as_str()).unwrap_or("").to_string();
    let ct_score = map.and_then(|m| m.get("team_ct")).and_then(|t| t.get("score")).and_then(|x| x.as_i64()).unwrap_or(0);
    let t_score = map.and_then(|m| m.get("team_t")).and_then(|t| t.get("score")).and_then(|x| x.as_i64()).unwrap_or(0);
    let round_phase = v.get("round").and_then(|r| r.get("phase")).and_then(|x| x.as_str()).unwrap_or("").to_string();
    let ms = v.get("player").and_then(|p| p.get("match_stats"));
    let k = ms.and_then(|m| m.get("kills")).and_then(|x| x.as_i64()).unwrap_or(0);
    let d = ms.and_then(|m| m.get("deaths")).and_then(|x| x.as_i64()).unwrap_or(0);
    let a = ms.and_then(|m| m.get("assists")).and_then(|x| x.as_i64()).unwrap_or(0);

    let now_ms = Utc::now().timestamp_millis();
    let sig = format!("{}|{}|{}:{}|{}|{}/{}/{}", map_name, phase, ct_score, t_score, round_phase, k, d, a);
    let mut should_push = false;
    let mut schedule_sync = false;
    {
        let mut st = state.lock().unwrap();
        if phase == "gameover" && st.gsi_last_phase != "gameover" && !st.gsi_post_match_scheduled {
            st.gsi_post_match_scheduled = true;
            schedule_sync = true;
        } else if phase == "live" || phase == "warmup" {
            st.gsi_post_match_scheduled = false;
        }
        st.gsi_last_phase = phase.clone();
        if sig != st.gsi_last_sig || now_ms - st.gsi_last_push_ms > 2000 {
            st.gsi_last_sig = sig;
            st.gsi_last_push_ms = now_ms;
            should_push = true;
        }
    }

    if should_push {
        post_json(json!({
            "type": "gsiState",
            "active": !map_name.is_empty(),
            "map": map_name,
            "phase": phase,
            "roundPhase": round_phase,
            "ctScore": ct_score,
            "tScore": t_score,
            "kills": k,
            "deaths": d,
            "assists": a
        }));
    }
    if schedule_sync {
        let sy = trigger_sync.clone();
        tokio::spawn(async move {
            tokio::time::sleep(std::time::Duration::from_secs(25)).await;
            sy();
            tokio::time::sleep(std::time::Duration::from_secs(50)).await;
            sy();
        });
    }
    Ok(())
}
