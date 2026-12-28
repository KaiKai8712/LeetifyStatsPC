use std::fs;
use std::path::Path;
use std::process::Command;
use reqwest::Client;
use serde_json::{json, Value};
use sha2::{Digest, Sha256};
use crate::state::{SharedState, APP_VERSION, GITHUB_OWNER, GITHUB_REPO};

pub fn compute_file_sha256_hex(path: &Path) -> String {
    let Ok(bytes) = fs::read(path) else { return String::new(); };
    let mut hasher = Sha256::new();
    hasher.update(&bytes);
    let out = hasher.finalize();
    out.iter().map(|b| format!("{:02x}", b)).collect()
}

pub fn is_folder_writable(dir: &Path) -> bool {
    let probe = dir.join(".leetify_write_test.tmp");
    match fs::write(&probe, b"ok") {
        Ok(_) => {
            let _ = fs::remove_file(&probe);
            true
        }
        Err(_) => false,
    }
}

pub fn build_update_status_payload(state: &SharedState) -> Value {
    let st = state.lock().unwrap();
    json!({
        "type": "updateStatus",
        "currentVersion": APP_VERSION,
        "latestTag": st.pending_remote_tag,
        "latestBuildId": st.pending_build_id,
        "isHotfix": st.pending_is_hotfix,
        "hasUpdate": st.pending_has_update,
        "checking": st.is_checking_update,
        "applying": st.is_applying_update,
        "autoUpdate": st.session.auto_update,
        "needsElevation": !is_folder_writable(&st.app_dir),
        "statusText": st.update_status_text
    })
}

pub async fn check_for_updates(state: &SharedState, http: &Client, _is_auto: bool) -> Value {
    {
        let mut st = state.lock().unwrap();
        st.is_checking_update = true;
        st.update_status_text = "正在檢查 GitHub 最新 Release...".to_string();
    }

    let api_url = format!(
        "https://api.github.com/repos/{}/{}/releases/tags/{}",
        GITHUB_OWNER, GITHUB_REPO, APP_VERSION
    );
    let mut remote_tag = String::new();
    let mut remote_dash_sha = String::new();
    let mut remote_exe_sha = String::new();
    let mut zip_url = format!(
        "https://github.com/{}/{}/releases/download/{}/aa_Download_This_LeetifyStatsPC_V4_Rust.zip",
        GITHUB_OWNER, GITHUB_REPO, APP_VERSION
    );

    if let Ok(resp) = http
        .get(&api_url)
        .header("Accept", "application/vnd.github+json")
        .send()
        .await
    {
        if resp.status().is_success() {
            if let Ok(v) = resp.json::<Value>().await {
                remote_tag = v.get("tag_name").and_then(|x| x.as_str()).unwrap_or("").to_string();
                if let Some(assets) = v.get("assets").and_then(|x| x.as_array()) {
                    for a in assets {
                        let name = a.get("name").and_then(|x| x.as_str()).unwrap_or("");
                        let dl = a.get("browser_download_url").and_then(|x| x.as_str()).unwrap_or("");
                        let mut dig = a.get("digest").and_then(|x| x.as_str()).unwrap_or("").to_string();
                        if let Some(rest) = dig.strip_prefix("sha256:") { dig = rest.to_string(); }
                        if name.eq_ignore_ascii_case("dashboard.html") && !dig.is_empty() {
                            remote_dash_sha = dig;
                        } else if name.eq_ignore_ascii_case("LeetifyStatsPC.exe") && !dig.is_empty() {
                            remote_exe_sha = dig;
                        }
                        if name.ends_with(".zip") && !dl.is_empty() {
                            zip_url = dl.to_string();
                        }
                    }
                }
            }
        }
    }

    let app_dir = state.lock().unwrap().app_dir.clone();
    let exe_path = std::env::current_exe().unwrap_or_else(|_| app_dir.join("LeetifyStatsPC.exe"));
    let local_dash = compute_file_sha256_hex(&app_dir.join("dashboard.html"));
    let local_exe = compute_file_sha256_hex(&exe_path);

    let mut st = state.lock().unwrap();
    st.is_checking_update = false;
    if remote_tag.is_empty() {
        st.update_status_text = "無法連線至 GitHub 檢查更新（請確認網路狀態）".to_string();
    } else {
        let tag_diff = !remote_tag.eq_ignore_ascii_case(APP_VERSION);
        let dash_diff = !remote_dash_sha.is_empty() && !local_dash.is_empty() && !remote_dash_sha.eq_ignore_ascii_case(&local_dash);
        let exe_diff = !remote_exe_sha.is_empty() && !local_exe.is_empty() && !remote_exe_sha.eq_ignore_ascii_case(&local_exe);
        let found = tag_diff || dash_diff || exe_diff;
        let short_hash = if remote_dash_sha.len() >= 7 {
            &remote_dash_sha[..7]
        } else if remote_exe_sha.len() >= 7 {
            &remote_exe_sha[..7]
        } else {
            ""
        };
        st.pending_remote_tag = remote_tag.clone();
        st.pending_build_id = if short_hash.is_empty() { remote_tag.clone() } else { format!("{}-{}", remote_tag, short_hash) };
        st.pending_is_hotfix = !tag_diff && found;
        st.pending_download_url = zip_url;
        st.pending_has_update = found;
        st.update_status_text = if found {
            format!("發現 GitHub 新版本（{}），點擊即可保留本機資料一鍵升級", if st.pending_is_hotfix { format!("{} 熱修更新", remote_tag) } else { remote_tag })
        } else {
            format!("目前已是最新版本（{}），仍可手動重新同步程式檔", remote_tag)
        };
    }
    drop(st);
    build_update_status_payload(state)
}

pub async fn apply_update(state: &SharedState, http: &Client) -> Result<(), String> {
    let (zip_url, app_dir) = {
        let mut st = state.lock().unwrap();
        st.is_applying_update = true;
        st.update_status_text = "正在從 GitHub 下載更新套件...".to_string();
        let u = if st.pending_download_url.is_empty() {
            format!("https://github.com/{}/{}/releases/download/{}/aa_Download_This_LeetifyStatsPC_V4_Rust.zip", GITHUB_OWNER, GITHUB_REPO, APP_VERSION)
        } else {
            st.pending_download_url.clone()
        };
        (u, st.app_dir.clone())
    };

    let bytes = http
        .get(&zip_url)
        .timeout(std::time::Duration::from_secs(90))
        .send()
        .await
        .map_err(|e| e.to_string())?
        .bytes()
        .await
        .map_err(|e| e.to_string())?;

    let tmp_dir = std::env::temp_dir().join(format!("LeetifyStatsPC_Upd_{}", std::process::id()));
    let _ = fs::remove_dir_all(&tmp_dir);
    fs::create_dir_all(&tmp_dir).map_err(|e| e.to_string())?;
    let zip_path = tmp_dir.join("update.zip");
    fs::write(&zip_path, &bytes).map_err(|e| e.to_string())?;

    // Extract safely keeping only program files
    let file = fs::File::open(&zip_path).map_err(|e| e.to_string())?;
    let mut archive = zip::ZipArchive::new(file).map_err(|e| e.to_string())?;
    let extract_dir = tmp_dir.join("extracted");
    fs::create_dir_all(&extract_dir).map_err(|e| e.to_string())?;
    for i in 0..archive.len() {
        let mut entry = archive.by_index(i).map_err(|e| e.to_string())?;
        let Some(name) = entry.enclosed_name().map(|p| p.to_path_buf()) else { continue; };
        let out_path = extract_dir.join(name);
        if entry.is_dir() {
            let _ = fs::create_dir_all(&out_path);
        } else {
            if let Some(par) = out_path.parent() { let _ = fs::create_dir_all(par); }
            let mut out_f = fs::File::create(&out_path).map_err(|e| e.to_string())?;
            std::io::copy(&mut entry, &mut out_f).map_err(|e| e.to_string())?;
        }
    }

    let bat_path = tmp_dir.join("apply_update.bat");
    let exe_target = app_dir.join("LeetifyStatsPC.exe");
    let bat = format!(
        "@echo off\r\n\
        timeout /t 1 /nobreak >nul\r\n\
        for %%F in (LeetifyStatsPC.exe dashboard.html app.ico) do (\r\n\
          if exist \"{src}\\%%F\" copy /Y \"{src}\\%%F\" \"{dst}\\%%F\" >nul\r\n\
        )\r\n\
        start \"\" /D \"{dst}\" \"{exe}\"\r\n\
        rmdir /S /Q \"{tmp}\" >nul 2>&1\r\n",
        src = extract_dir.to_string_lossy(),
        dst = app_dir.to_string_lossy(),
        exe = exe_target.to_string_lossy(),
        tmp = tmp_dir.to_string_lossy()
    );
    fs::write(&bat_path, bat).map_err(|e| e.to_string())?;

    if is_folder_writable(&app_dir) {
        let _ = Command::new("cmd.exe").args(["/C", &bat_path.to_string_lossy()]).spawn();
    } else {
        let ps = format!("Start-Process -FilePath 'cmd.exe' -ArgumentList '/C \"{}\"' -Verb RunAs -WindowStyle Hidden", bat_path.to_string_lossy());
        let _ = Command::new("powershell.exe").args(["-NoProfile", "-Command", &ps]).spawn();
    }
    Ok(())
}
