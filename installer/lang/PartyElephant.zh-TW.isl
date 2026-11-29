; 派對大象 Party Elephant 安裝程式：繁體中文訊息（覆寫 ChineseTraditional.isl 並加入自訂訊息）。
; 鍵值請與 PartyElephant.en.isl 保持一致。UTF-8（Inno Setup 6.3 起不需要 BOM）。

[Messages]
WelcomeLabel1=歡迎安裝 [name]！
WelcomeLabel2=本程式會在這台電腦上安裝 [name/ver]：電視端遊戲、遊戲伺服器，以及遊戲 Wi-Fi 熱點所需的一次性網路設定（登入頁面導向項目、防火牆規則、最多 36 支手機）。安裝完成後，遊戲不會再要求系統管理員權限。%n%n玩家只需要手機的瀏覽器。%n%n請先關閉派對大象再繼續。
FinishedHeadingLabel=派對大象準備好了！
FinishedLabel=[name] 已安裝完成。從「開始」功能表的「派對大象 Party Elephant」捷徑啟動，接上電視，派對開始！
FinishedLabelNoIcons=[name] 已安裝完成。
ConfirmUninstall=要從這台電腦移除 %1 嗎？%n%n移除時也會移除遊戲的網路設定，並還原你自己的行動熱點設定。之後會詢問是否保留你的設定、存檔、遊戲紀錄與禮物照片。

[CustomMessages]
AppShortcutComment=一台電視、最多 36 支手機的派對遊戲
StubBuildNotice=%n%n測試版本：電視端遊戲只是暫代程式（尚未匯出 Godot 遊戲）。這個版本只能測試伺服器、網路設定與安裝程式本身。

; 維護頁面（在已安裝的電腦上再次執行安裝程式，或在「已安裝的應用程式」按「修改」）
MaintTitle=派對大象已經安裝
MaintSubtitle=修復或移除目前的安裝。
MaintPromptSame=已安裝版本 %1，位置：%n%2%n%n你想要做什麼？
MaintPromptOther=已安裝版本 %1，位置：%n%2%n%n這個安裝程式是版本 %3。你想要做什麼？
MaintRepair=修復(&R)：重新安裝所有程式檔案並重新套用網路設定（保留設定、存檔、紀錄與照片）
MaintUpdate=更新到版本 %1(&U)：替換所有程式檔案並重新套用網路設定（保留設定、存檔、紀錄與照片）
MaintUninstall=從這台電腦移除派對大象(&M)
MaintUninstallerMissing=找不到移除程式（%1）。請先選擇「修復」，再移除遊戲。
ButtonRepair=修復(&R)
ReadyModeRepair=修復：重新安裝所有程式檔案，並重新套用網路設定。設定、存檔、遊戲紀錄與禮物照片都會保留。
ReadyModeUpdate=從版本 %1 更新：替換所有程式檔案，並重新套用網路設定。設定、存檔、遊戲紀錄與禮物照片都會保留。

; 網路設定
NetSetupStatus=正在設定網路（熱點登入頁面導向項目、防火牆規則、36 支手機上限）...
NetFailTitle=網路設定沒有完成
NetFailSubtitle=遊戲已經安裝，但在問題解決之前，手機可能無法加入。
NetFailMessage=遊戲已經安裝，但一次性的網路設定失敗了（結束代碼 %1）。遊戲會在網路選單中顯示這個問題。%n%n要重試：再次執行這個安裝程式並選擇「修復」。以下的詳細資訊也記錄在 %2。
NetFailMissingServer=找不到伺服器程式：%1
NetFailExec=無法啟動網路設定：%1
NetExit1=設定步驟失敗
NetExit2=參數錯誤
NetExit3=沒有以系統管理員權限執行
NetUninstStatus=正在移除網路設定並還原你的行動熱點設定...
NetUninstFailed=無法完整移除遊戲的網路設定（結束代碼 %1）。記錄檔：%2。%n%n遊戲本身仍會被移除。若要清除這些設定，請重新安裝遊戲後再移除一次。
NetUninstNoServer=找不到遊戲的伺服器程式（%1），因此無法移除網路設定（熱點登入頁面導向項目、防火牆規則、熱點上限）。請重新安裝遊戲後再移除，以清除這些設定。

; 關閉執行中的遊戲
AppRunning=派對大象正在執行。%n%n要現在關閉它嗎？遊戲會自動存檔，關閉時也會還原你的行動熱點設定。
AppNotClosed=派對大象在 %1 秒內沒有關閉。%n%n要強制關閉嗎？遊戲會持續自動存檔，但上次存檔之後的進度會遺失。
AppStillRunning=派對大象仍在執行。請關閉它（或在工作管理員中結束它）後再試一次。
AppRunningUnknown=派對大象似乎正從 %1 執行，但無法辨識該程式。請關閉它後再試一次。

; 移除時的使用者資料
DeleteDataPrompt=派對大象已經移除。%n%n要一併「刪除」你的設定、存檔、遊戲紀錄與禮物照片嗎？%n%n%1%n%n選「否」會保留它們（如果之後可能再安裝遊戲，建議保留）。這只包含執行移除程式的 Windows 帳戶；其他帳戶的資料夾不受影響。
DeleteDataFailed=%1 中有些檔案無法刪除。你可以自行刪除這個資料夾。
