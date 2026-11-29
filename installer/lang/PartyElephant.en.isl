; Party Elephant installer: English messages (overrides for compiler:Default.isl + custom messages).
; Keep the keys in sync with PartyElephant.zh-TW.isl; one language only (never the Chinese name here). UTF-8, no BOM needed (Inno Setup 6.3+).

[Messages]
WelcomeLabel1=Welcome to [name]!
WelcomeLabel2=This will install [name/ver] on this computer: the TV game, its server and the one-time network setup for the game's Wi-Fi hotspot (captive-portal entries, firewall rules, room for 36 phones). After this the game never needs to ask for administrator rights again.%n%nPlayers need nothing but their phone's browser.%n%nPlease close Party Elephant before continuing.
FinishedHeadingLabel=Party Elephant is ready!
FinishedLabel=[name] is installed. Start it from its Start menu shortcut, plug in the TV, and let the party begin.
FinishedLabelNoIcons=[name] is installed.
ConfirmUninstall=Remove %1 from this computer?%n%nThis also removes the game's network setup and puts your own Mobile Hotspot settings back. You will be asked afterwards whether to keep your settings, saves, game history and gift photos.

[CustomMessages]
AppTitle=Party Elephant
AppShortcutComment=Party game for up to 36 phones on one TV
StubBuildNotice=%n%nTEST BUILD: the TV game is a placeholder (the Godot export was not built). Only the server, the network setup and the installer itself can be tested with this build.

; maintenance page (setup run again on an installed copy, or "Modify" in Installed apps)
MaintTitle=Party Elephant is already installed
MaintSubtitle=Repair the installation or remove it.
MaintPromptSame=Version %1 is installed in:%n%2%n%nWhat would you like to do?
MaintPromptOther=Version %1 is installed in:%n%2%n%nThis setup contains version %3. What would you like to do?
MaintRepair=&Repair: reinstall every program file and set up the network again (settings, saves, history and photos are kept)
MaintUpdate=&Update to version %1: replace every program file and set up the network again (settings, saves, history and photos are kept)
MaintUninstall=Re&move Party Elephant from this computer
MaintUninstallerMissing=The uninstaller could not be found (%1). Choose Repair first, then remove the game.
ButtonRepair=&Repair
ReadyModeRepair=Repair: every program file is reinstalled and the network setup is applied again. Settings, saves, history and gift photos are kept.
ReadyModeUpdate=Update from version %1: every program file is replaced and the network setup is applied again. Settings, saves, history and gift photos are kept.

; network setup
NetSetupStatus=Setting up the network (hotspot captive-portal entries, firewall rules, 36-phone limit)...
NetFailTitle=Network setup did not complete
NetFailSubtitle=The game is installed, but phones may not be able to join until this is fixed.
NetFailMessage=The game was installed, but its one-time network setup failed (exit code %1). The game will show the problem in its network menu.%n%nTo try again: run this setup again and choose Repair. The details below are also in %2.
NetFailMissingServer=The server program is missing: %1
NetFailExec=Could not start the network setup: %1
NetExit1=the setup step failed
NetExit2=invalid arguments
NetExit3=not running with administrator rights
NetUninstStatus=Removing the network setup and restoring your Mobile Hotspot settings...
NetUninstFailed=The game's network setup could not be removed completely (exit code %1). Its log is %2.%n%nThe game itself is being removed anyway. To clean up, install the game again and then uninstall it once more.
NetUninstNoServer=The game's server program is missing (%1), so the network setup (hotspot captive-portal entries, firewall rules, hotspot limit) cannot be removed. Install the game again and then uninstall it to remove them.

; closing the running game
AppRunning=Party Elephant is running.%n%nClose it now? The game saves automatically, and your Mobile Hotspot settings are restored when it closes.
AppNotClosed=Party Elephant did not close within %1 seconds.%n%nForce it to close? The game is autosaved continuously, but anything since the last save is lost.
AppStillRunning=Party Elephant is still running. Close it (or end it in Task Manager) and try again.
AppRunningUnknown=Party Elephant appears to be running from %1, but it could not be identified. Close it and try again.

; user data on uninstall
DeleteDataPrompt=Party Elephant has been removed.%n%nAlso DELETE your settings, saves, game history and gift photos?%n%n%1%n%nChoose No to keep them (recommended if you may install the game again). This only covers the Windows account that runs this uninstall; other accounts keep their own folder.
DeleteDataFailed=Some files in %1 could not be deleted. You can delete the folder yourself.
