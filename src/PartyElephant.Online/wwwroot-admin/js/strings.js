// UI strings for the admin console (en, zh-TW), written by astra with the design; keys match index.html data-i18n and admin.js.
export const STRINGS = {
  en: {
    // Application
    "app.title": "Party Elephant Online - Admin",
    "app.brand": "Party Elephant Online",
    "app.admin": "Admin",
    "lang.switch": "Switch to Traditional Chinese",

    // Navigation
    "nav.label": "Admin navigation",
    "nav.skip": "Skip to content",
    "nav.live": "Live",
    "nav.settings": "Settings",
    "nav.players": "Players",
    "nav.health": "Health",
    "nav.export": "Export",

    // Common
    "common.loading": "Loading…",
    "common.loadError": "Could not load data.",
    "common.empty": "No data available.",
    "common.yes": "Yes",
    "common.no": "No",
    "common.confirm": "Confirm",
    "common.cancel": "Cancel",
    "common.retry": "Retry",
    "common.search": "Search",
    "common.dismiss": "Dismiss",

    // Errors
    "error.generic": "Something went wrong. Please try again.",
    "error.network": "Cannot reach the server. Check your connection and try again.",
    "error.signedOut": "You’ve been signed out. Please sign in again.",
    "error.notAdmin": "Your account does not have administrator access.",
    "error.server": "The server encountered an error. Please try again later.",

    // Authentication
    "auth.signout": "Sign out",
    "nav.backToGame": "Back to the game",
    "auth.restricted": "Restricted to authorised administrators.",

    "signin.title": "TMC company sign-in",
    "signin.intro": "Use your company account to continue.",
    "signin.account": "Employee ID or e-mail",
    "signin.password": "Password",
    "signin.submit": "Sign in",
    "signin.errMissing": "Enter your employee ID or e-mail and password.",
    "signin.errBad": "Incorrect employee ID, e-mail or password.",
    "signin.errThrottled": "Too many attempts. Wait {n} s before trying again.",
    "signin.errServer": "The sign-in service is unavailable. Please try again later.",

    "denied.title": "Admin access required",
    "denied.message": "Your account is signed in but does not have administrator access. Contact IT if you need access.",

    // Connection
    "conn.connecting": "Connecting",
    "conn.ok": "Live",
    "conn.stale": "Updates delayed",
    "conn.error": "Disconnected",
    "conn.updated": "Updated {ago}",

    // Relative time
    "time.secondsAgo": "{n} s ago",
    "time.minutesAgo": "{n} min ago",
    "time.hoursAgo": "{n} h ago",
    "time.daysAgo": "{n} d ago",

    // Units
    "unit.secondsShort": "s",
    "unit.ms": "ms",
    "unit.players": "players",
    "unit.laps": "laps",
    "unit.pointsShort": "pts",

    // Live overview
    "live.title": "Live overview",
    "live.refresh": "Automatically refreshes every 2 seconds.",
    "live.rotation": "Rotation",
    "live.onair": "On air",
    "live.idle": "Idle",
    "live.idleTitle": "Waiting in the lobby",
    "live.idleDescription": "No human players are online. Play resumes when someone joins.",
    "live.remaining": "Time remaining",
    "live.sequence": "Minigame order",
    "live.players": "Players",
    "live.humans": "Humans only",
    "live.lateHint": "Late arrivals play from the next minigame.",
    "live.bots": "Bots",
    "live.standings": "Rotation standings",
    "live.skip": "Skip to next minigame",
    "live.reset": "Reset rotation",
    "live.podiumTitle": "Rotation podium",
    "live.noGame": "No active minigame",
    "live.noSequence": "No minigames scheduled.",
    "live.noPlayers": "No human players have joined yet.",
    "live.noPlayersIdle": "Waiting for a human player to join.",
    "live.noBots": "No bots in play.",
    "live.noStandings": "Standings will appear after the first round.",

    // Game phases
    "phase.lobby": "Lobby",
    "phase.practice": "Practice",
    "phase.countdown": "Countdown",
    "phase.playing": "Playing",
    "phase.results": "Round results",
    "phase.podium": "Podium",

    // Rotation sequence
    "step.done": "Completed",
    "step.current": "Current",
    "step.upcoming": "Upcoming",

    // Player connection status
    "status.connected": "Connected",
    "status.late": "Late arrival",
    "status.spectating": "Spectating",
    "status.disconnected": "Disconnected",

    // Ping grades
    "ping.good": "Good",
    "ping.ok": "Fair",
    "ping.bad": "Poor",

    // Bots
    "bot.easy": "Easy",

    // Table columns
    "col.player": "Player",
    "col.name": "Name",
    "col.ping": "Ping",
    "col.status": "Status",
    "col.place": "Place",
    "col.points": "Points",
    "col.rounds": "Rounds",
    "col.game": "Minigame",
    "col.wins": "Wins",
    "col.avgPlace": "Avg. place",
    "col.finalPlace": "Final place",

    // Settings
    "settings.title": "Settings",
    "settings.intro": "Configure the perpetual game, minigame rotation and host.",
    "settings.timing": "Players & timing",
    "settings.minPlayers": "Minimum players",
    "settings.minPlayersHint": "Easy bots fill empty seats. Set to 0 to disable filling.",
    "settings.practiceCap": "Practice time cap",
    "settings.practiceHint": "0–600 seconds. Default 60.",
    "settings.podium": "Podium duration",
    "settings.podiumHint": "1–600 seconds. Default 20.",
    "settings.idleGrace": "Idle grace period",
    "settings.idleHint": "Time to wait after the last human leaves. Default 15 seconds.",
    "settings.games": "Minigames",
    "settings.enabledGames": "Enabled minigames",
    "settings.gamesHint": "Enable at least one minigame per rotation.",
    "settings.enabledCount": "{n} of {of} on",
    "settings.rallyLaps": "Jingle Rally laps",
    "settings.rallyHint": "1–9 laps. Default 3.",
    "settings.host": "Host & commentary",
    "settings.voice": "Host voice",
    "settings.voiceHint": "Read host lines aloud using text-to-speech.",
    "settings.banterQuiet": "Quiet before banter",
    "settings.banterQuietHint": "During a game the hosts chat or joke only after this long without a notable event. 0 = no wait. Default 15 seconds.",
    "settings.banterGap": "Banter spacing in games",
    "settings.banterGapHint": "At most one banter exchange per this many seconds of play. 0 = no limit. Default 55 seconds.",
    "settings.lobbyChatGap": "Lobby chatter spacing",
    "settings.lobbyChatGapHint": "In the lobby and practice, chatter (jokes, trivia, records) at most once per this many seconds. 0 = no limit. Default 45 seconds.",
    "settings.writer": "AI host writer",
    "settings.writerHint": "Generate host lines with an LLM. Off by default.",
    "settings.paid": "Paid",
    "settings.writerCost": "Usage incurs additional charges.",
    "settings.save": "Save changes",
    "settings.unsaved": "Unsaved changes",
    "settings.upToDate": "All changes saved",
    "settings.errRange": "Enter a whole number from {min} to {max}.",
    "settings.errGames": "Enable at least one minigame.",
    "settings.errServerField": "The server rejected this value. Check it and try again.",
    "settings.errFix": "Fix the highlighted fields before saving.",

    // Player directory
    "players.title": "Players",
    "players.intro": "Find an employee, review their game history and manage access.",
    "players.directory": "Player directory",
    "players.search": "Search by name or employee ID",
    "players.placeholder": "Name or employee ID",
    "players.noMatch": "No matching players. Try another name or employee ID.",
    "players.none": "No player records yet.",

    // Player labels
    "player.banned": "Banned",
    "player.bot": "Bot",
    "player.left": "Left",
    "player.lastSeen": "Last seen",
    "player.lastSeenAgo": "Last seen {ago}",

    // Player profile
    "profile.title": "Player profile",
    "profile.select": "Select a player to view their profile.",
    "profile.preferences": "Preferences",
    "profile.games": "Minigame history",
    "profile.rounds": "Recent rounds",
    "profile.rotations": "Rotations",
    "profile.ban": "Ban player",
    "profile.unban": "Unban player",
    "profile.notFound": "Player not found. Select another player.",
    "profile.noGames": "No minigame history yet.",
    "profile.noRounds": "No rounds recorded yet.",
    "profile.noRotations": "No completed rotations yet.",

    // Player preferences
    "pref.avatar": "Avatar",
    "pref.car": "Car",
    "pref.paint": "Paint",
    "pref.talent": "Talent",
    "pref.language": "Language",
    "pref.graphics": "Graphics",
    "pref.voiceMute": "Voice muted",

    // Round source
    "source.online": "Online",
    "source.party": "Party",

    // Service health
    "health.title": "Service health",
    "health.intro": "Check sign-in, host services and the internet route.",
    "health.latency": "Latency",
    "health.checked": "Last checked",
    "health.ok": "Healthy",
    "health.degraded": "Degraded",
    "health.down": "Down",
    "health.disabled": "Disabled",

    // Service purposes
    "service.directory": "Company sign-in",
    "service.tts": "Host voice synthesis",
    "service.writer": "AI-generated host lines",
    "service.tunnel": "Internet route via Azure",

    // Export
    "export.title": "Export",
    "export.intro": "Download game records for reporting.",
    "export.rounds": "Round history",
    "export.columns": "CSV with round date, player, employee ID, minigame, place, points and source.",
    "export.download": "Download CSV",

    // Confirmation dialogs
    "confirm.title": "Confirm action",
    "confirm.skipTitle": "Skip this minigame?",
    "confirm.skipText": "End the current minigame now and move on to {next}?",
    "confirm.skipTextPodium": "End the podium now and start the next rotation?",
    "confirm.resetTitle": "Reset rotation?",
    "confirm.resetText": "Reset rotation #{n}? Standings are cleared and a new rotation starts from the first minigame. This cannot be undone.",
    "confirm.banTitle": "Ban player?",
    "confirm.banText": "Ban {name} ({id})? They will be removed from the game and cannot sign in to play until unbanned.",
    "confirm.unbanTitle": "Unban player?",
    "confirm.unbanText": "Unban {name} ({id})? They will be able to sign in and play again.",

    // Toasts
    "toast.saved": "Settings saved.",
    "toast.saveFailed": "Could not save settings. Please try again.",
    "toast.skipped": "Skipped to the next stage.",
    "toast.reset": "Rotation reset.",
    "toast.banned": "{name} banned.",
    "toast.unbanned": "{name} unbanned.",

    // Official minigame names
    "game.rally": "Jingle Rally",
    "game.pop": "Jingle Pop",
    "game.sizzle": "Sizzle Cube",
    "game.glide": "Glide Academy",
    "game.trapdoor": "Trapdoor Twirl",
    "game.bumper": "Bumper Bash"
  },

  'zh-TW': {
    // 應用程式
    "app.title": "派對大象 Online 管理台",
    "app.brand": "派對大象 Online",
    "app.admin": "管理台",
    "lang.switch": "切換為英文",

    // 導覽
    "nav.label": "管理台導覽",
    "nav.skip": "跳至主要內容",
    "nav.live": "即時",
    "nav.settings": "設定",
    "nav.players": "玩家",
    "nav.health": "服務狀態",
    "nav.export": "匯出",

    // 通用
    "common.loading": "載入中…",
    "common.loadError": "無法載入資料。",
    "common.empty": "目前沒有資料。",
    "common.yes": "是",
    "common.no": "否",
    "common.confirm": "確認",
    "common.cancel": "取消",
    "common.retry": "重試",
    "common.search": "搜尋",
    "common.dismiss": "關閉",

    // 錯誤
    "error.generic": "發生錯誤，請再試一次。",
    "error.network": "無法連線至伺服器，請檢查網路連線後重試。",
    "error.signedOut": "已登出，請重新登入。",
    "error.notAdmin": "你的帳號沒有管理員權限。",
    "error.server": "伺服器發生錯誤，請稍後再試。",

    // 登入與權限
    "auth.signout": "登出",
    "nav.backToGame": "回到遊戲",
    "auth.restricted": "僅限授權管理員使用。",

    "signin.title": "TMC 公司帳號登入",
    "signin.intro": "請使用公司帳號登入。",
    "signin.account": "員工編號或電子郵件",
    "signin.password": "密碼",
    "signin.submit": "登入",
    "signin.errMissing": "請輸入員工編號或電子郵件及密碼。",
    "signin.errBad": "員工編號、電子郵件或密碼錯誤。",
    "signin.errThrottled": "嘗試次數過多，請等候 {n} 秒後再試。",
    "signin.errServer": "登入服務暫時無法使用，請稍後再試。",

    "denied.title": "需要管理員權限",
    "denied.message": "你已登入，但此帳號沒有管理員權限。如需使用管理台，請聯絡資訊部門。",

    // 連線狀態
    "conn.connecting": "連線中",
    "conn.ok": "即時連線",
    "conn.stale": "更新延遲",
    "conn.error": "連線中斷",
    "conn.updated": "{ago}更新",

    // 相對時間
    "time.secondsAgo": "{n} 秒前",
    "time.minutesAgo": "{n} 分鐘前",
    "time.hoursAgo": "{n} 小時前",
    "time.daysAgo": "{n} 天前",

    // 單位
    "unit.secondsShort": "秒",
    "unit.ms": "ms",
    "unit.players": "人",
    "unit.laps": "圈",
    "unit.pointsShort": "分",

    // 即時概況
    "live.title": "即時概況",
    "live.refresh": "每 2 秒自動更新。",
    "live.rotation": "輪次",
    "live.onair": "運行中",
    "live.idle": "待機中",
    "live.idleTitle": "大廳待機中",
    "live.idleDescription": "目前沒有真人玩家在線上，玩家加入後會自動繼續遊戲。",
    "live.remaining": "剩餘時間",
    "live.sequence": "小遊戲順序",
    "live.players": "玩家",
    "live.humans": "僅顯示真人",
    "live.lateHint": "中途加入的玩家將從下一個小遊戲開始參加。",
    "live.bots": "電腦玩家",
    "live.standings": "本輪排行榜",
    "live.skip": "跳至下一個小遊戲",
    "live.reset": "重設輪次",
    "live.podiumTitle": "本輪頒獎台",
    "live.noGame": "目前沒有進行中的小遊戲",
    "live.noSequence": "目前沒有排定的小遊戲。",
    "live.noPlayers": "尚無真人玩家加入。",
    "live.noPlayersIdle": "等待真人玩家加入。",
    "live.noBots": "目前沒有電腦玩家。",
    "live.noStandings": "第一場遊戲結束後會顯示排名。",

    // 遊戲階段
    "phase.lobby": "大廳",
    "phase.practice": "練習中",
    "phase.countdown": "倒數中",
    "phase.playing": "遊戲中",
    "phase.results": "本場結算",
    "phase.podium": "頒獎台",

    // 小遊戲進度
    "step.done": "已完成",
    "step.current": "目前進度",
    "step.upcoming": "尚未開始",

    // 玩家連線狀態
    "status.connected": "已連線",
    "status.late": "中途加入",
    "status.spectating": "觀戰中",
    "status.disconnected": "已斷線",

    // 延遲品質
    "ping.good": "良好",
    "ping.ok": "普通",
    "ping.bad": "不佳",

    // 電腦玩家
    "bot.easy": "簡單",

    // 表格欄位
    "col.player": "玩家",
    "col.name": "名稱",
    "col.ping": "延遲",
    "col.status": "狀態",
    "col.place": "名次",
    "col.points": "積分",
    "col.rounds": "場次",
    "col.game": "小遊戲",
    "col.wins": "勝場",
    "col.avgPlace": "平均名次",
    "col.finalPlace": "最終名次",

    // 設定
    "settings.title": "遊戲設定",
    "settings.intro": "調整常駐遊戲的玩家人數、輪次與主持人設定。",
    "settings.timing": "玩家人數與時間",
    "settings.minPlayers": "最低玩家人數",
    "settings.minPlayersHint": "由簡單難度的電腦玩家補足人數。設為 0 可停用自動補位。",
    "settings.practiceCap": "練習時間上限",
    "settings.practiceHint": "0～600 秒，預設 60 秒。",
    "settings.podium": "頒獎台顯示時間",
    "settings.podiumHint": "1～600 秒，預設 20 秒。",
    "settings.idleGrace": "待機前等候時間",
    "settings.idleHint": "最後一位真人玩家離開後，等候多久才進入待機。預設 15 秒。",
    "settings.games": "小遊戲",
    "settings.enabledGames": "啟用的小遊戲",
    "settings.gamesHint": "每輪至少須啟用一個小遊戲。",
    "settings.enabledCount": "已啟用 {n} / {of}",
    "settings.rallyLaps": "叮噹飆車圈數",
    "settings.rallyHint": "1～9 圈，預設 3 圈。",
    "settings.host": "主持人與旁白",
    "settings.voice": "主持人語音",
    "settings.voiceHint": "使用語音合成朗讀主持人台詞。",
    "settings.banterQuiet": "閒聊前的安靜時間",
    "settings.banterQuietHint": "遊戲中要這麼久沒有重要事件，主持人才會閒聊或說笑。0 表示不等待。預設 15 秒。",
    "settings.banterGap": "遊戲中閒聊間隔",
    "settings.banterGapHint": "遊戲進行時，每隔這麼久最多一段閒聊。0 表示不限制。預設 55 秒。",
    "settings.lobbyChatGap": "大廳閒聊間隔",
    "settings.lobbyChatGapHint": "在大廳與練習時，閒聊（笑話、小知識、戰績）每隔這麼久最多一次。0 表示不限制。預設 45 秒。",
    "settings.writer": "AI 主持人撰稿",
    "settings.writerHint": "使用大型語言模型（LLM）產生主持人台詞，預設關閉。",
    "settings.paid": "付費",
    "settings.writerCost": "啟用後會依使用量額外計費。",
    "settings.save": "儲存變更",
    "settings.unsaved": "有尚未儲存的變更",
    "settings.upToDate": "所有變更已儲存",
    "settings.errRange": "請輸入 {min} 到 {max} 之間的整數。",
    "settings.errGames": "請至少啟用一個小遊戲。",
    "settings.errServerField": "伺服器不接受此設定值，請檢查後重試。",
    "settings.errFix": "請先修正標示的欄位，再儲存設定。",

    // 玩家名單
    "players.title": "玩家管理",
    "players.intro": "搜尋員工、查看遊戲紀錄及管理遊戲權限。",
    "players.directory": "玩家名單",
    "players.search": "依姓名或員工編號搜尋",
    "players.placeholder": "姓名或員工編號",
    "players.noMatch": "找不到符合的玩家，請嘗試其他姓名或員工編號。",
    "players.none": "尚無玩家紀錄。",

    // 玩家標籤
    "player.banned": "已停權",
    "player.bot": "電腦",
    "player.left": "已離開",
    "player.lastSeen": "上次上線",
    "player.lastSeenAgo": "上次上線於 {ago}",

    // 玩家資料
    "profile.title": "玩家資料",
    "profile.select": "選擇一位玩家以查看詳細資料。",
    "profile.preferences": "偏好設定",
    "profile.games": "小遊戲戰績",
    "profile.rounds": "近期遊戲紀錄",
    "profile.rotations": "輪次紀錄",
    "profile.ban": "停權",
    "profile.unban": "解除停權",
    "profile.notFound": "找不到這位玩家，請選擇其他玩家。",
    "profile.noGames": "尚無小遊戲戰績。",
    "profile.noRounds": "尚無遊戲紀錄。",
    "profile.noRotations": "尚無已完成的輪次紀錄。",

    // 玩家偏好設定
    "pref.avatar": "角色",
    "pref.car": "車款",
    "pref.paint": "車色",
    "pref.talent": "天賦",
    "pref.language": "語言",
    "pref.graphics": "畫質",
    "pref.voiceMute": "語音靜音",

    // 遊戲來源
    "source.online": "線上",
    "source.party": "派對",

    // 服務狀態
    "health.title": "服務狀態",
    "health.intro": "查看登入服務、主持人服務及對外網路連線狀態。",
    "health.latency": "延遲",
    "health.checked": "上次檢查",
    "health.ok": "正常",
    "health.degraded": "效能下降",
    "health.down": "服務中斷",
    "health.disabled": "已停用",

    // 服務用途
    "service.directory": "公司帳號登入",
    "service.tts": "主持人語音合成",
    "service.writer": "AI 主持人台詞生成",
    "service.tunnel": "透過 Azure 對外連線",

    // 匯出
    "export.title": "匯出",
    "export.intro": "下載遊戲紀錄以製作報表。",
    "export.rounds": "遊戲場次紀錄",
    "export.columns": "CSV 欄位包含遊戲日期、玩家姓名、員工編號、小遊戲、名次、積分及來源。",
    "export.download": "下載 CSV",

    // 確認對話框
    "confirm.title": "確認操作",
    "confirm.skipTitle": "要跳過這個小遊戲嗎？",
    "confirm.skipText": "要立即結束目前的小遊戲，前往「{next}」嗎？",
    "confirm.skipTextPodium": "要立即結束頒獎，開始下一輪遊戲嗎？",
    "confirm.resetTitle": "要重設輪次嗎？",
    "confirm.resetText": "確定要重設第 {n} 輪嗎？本輪排名將會清空，並從第一個小遊戲開始新的一輪。此操作無法復原。",
    "confirm.banTitle": "要將玩家停權嗎？",
    "confirm.banText": "確定要將 {name}（{id}）停權嗎？該玩家將立即被移出遊戲，解除停權前無法登入遊玩。",
    "confirm.unbanTitle": "要解除玩家停權嗎？",
    "confirm.unbanText": "確定要解除 {name}（{id}）的停權嗎？該玩家將可重新登入遊玩。",

    // 操作通知
    "toast.saved": "設定已儲存。",
    "toast.saveFailed": "無法儲存設定，請再試一次。",
    "toast.skipped": "已跳至下一階段。",
    "toast.reset": "輪次已重設。",
    "toast.banned": "{name} 已停權。",
    "toast.unbanned": "{name} 已解除停權。",

    // 小遊戲正式名稱
    "game.rally": "叮噹飆車",
    "game.pop": "叮噹爆爆樂",
    "game.sizzle": "滋滋骰子牛",
    "game.glide": "滑翔學園",
    "game.trapdoor": "陷阱轉轉樂",
    "game.bumper": "碰碰大亂鬥"
  }
};
