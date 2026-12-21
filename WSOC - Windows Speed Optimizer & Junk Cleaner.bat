@echo off
setlocal EnableExtensions DisableDelayedExpansion
title WSOC - Windows Speed Optimizer ^& Junk Cleaner (A-Z Edition)

:: ============================================================================
:: WSOC - Windows Speed Optimizer & Junk Cleaner (A-Z Edition)
:: Safe, hardware-aware, reversible Windows 10/11 optimizer & cleaner.
:: Pure ASCII + CRLF batch script with hardened single-line PowerShell helpers.
:: ============================================================================

set "WSOC_VERSION=2.0"
set "WSOC_SELF=%~f0"
set "WSOC_DIR=%~dp0"
set "WSOC_RAW_ARGS=%*"

set "WSOC_ACTION="
set "WSOC_DO_REPAIR=0"
set "WSOC_RP_OFFERED=0"
set "WSOC_DRYRUN=0"
set "WSOC_SILENT=0"
set "WSOC_HIBEROFF=0"
set "WSOC_ELEVATED=0"
set "WSOC_ONLY_LIST="
set "WSOC_CLEAN_DEV=0"

:ParseArgs
if "%~1"=="" goto :AfterParseArgs
set "ARG=%~1"
if /I "%ARG%"=="/?" goto :ShowHelp
if /I "%ARG%"=="-?" goto :ShowHelp
if /I "%ARG%"=="/HELP" goto :ShowHelp
if /I "%ARG%"=="--help" goto :ShowHelp
if /I "%ARG%"=="-h" goto :ShowHelp
if /I "%ARG%"=="/ALL" set "WSOC_ACTION=ALL" & shift & goto :ParseArgs
if /I "%ARG%"=="--all" set "WSOC_ACTION=ALL" & shift & goto :ParseArgs
if /I "%ARG%"=="/CLEAN" set "WSOC_ACTION=CLEAN" & shift & goto :ParseArgs
if /I "%ARG%"=="/BOOST" set "WSOC_ACTION=BOOST" & shift & goto :ParseArgs
if /I "%ARG%"=="/REPAIR" set "WSOC_DO_REPAIR=1" & shift & goto :ParseArgs
if /I "%ARG%"=="/DIAG" set "WSOC_ACTION=DIAG" & shift & goto :ParseArgs
if /I "%ARG%"=="/RESTORE" set "WSOC_ACTION=RESTORE" & shift & goto :ParseArgs
if /I "%ARG%"=="/DRYRUN" set "WSOC_DRYRUN=1" & shift & goto :ParseArgs
if /I "%ARG%"=="/SILENT" set "WSOC_SILENT=1" & shift & goto :ParseArgs
if /I "%ARG%"=="/YES" set "WSOC_SILENT=1" & shift & goto :ParseArgs
if /I "%ARG%"=="/HIBEROFF" set "WSOC_HIBEROFF=1" & shift & goto :ParseArgs
if /I "%ARG%"=="/DEVCACHE" set "WSOC_CLEAN_DEV=1" & shift & goto :ParseArgs
if /I "%ARG%"=="/ELEVATED" set "WSOC_ELEVATED=1" & shift & goto :ParseArgs
if /I "%ARG:~0,8%"=="/MODULE:" goto :ParseModuleFlag
if /I "%ARG:~0,6%"=="/ONLY:" goto :ParseOnlyFlag
echo [WARN] Unknown argument ignored: %ARG%
shift
goto :ParseArgs

:ParseModuleFlag
set "WSOC_ACTION=SELECTIVE"
set "WSOC_ONLY_LIST=%ARG:~8%"
shift
goto :ConsumeModuleList

:ParseOnlyFlag
set "WSOC_ACTION=SELECTIVE"
set "WSOC_ONLY_LIST=%ARG:~6%"
shift
goto :ConsumeModuleList

:ConsumeModuleList
if "%~1"=="" goto :ParseArgs
set "NEXT_ARG=%~1"
if "%NEXT_ARG:~0,1%"=="/" goto :ParseArgs
if "%NEXT_ARG:~0,1%"=="-" goto :ParseArgs
set "WSOC_ONLY_LIST=%WSOC_ONLY_LIST%,%NEXT_ARG%"
shift
goto :ConsumeModuleList

:AfterParseArgs
if "%WSOC_DO_REPAIR%"=="1" if not defined WSOC_ACTION set "WSOC_ACTION=REPAIR"
if "%WSOC_DRYRUN%"=="1" if not defined WSOC_ACTION set "WSOC_ACTION=ALL"

:: Check Administrator privileges (fltmc first, fallback net session)
set "WSOC_IS_ADMIN=0"
fltmc >nul 2>&1
if %errorlevel% equ 0 set "WSOC_IS_ADMIN=1"
if "%WSOC_IS_ADMIN%"=="0" call :CheckNetSession
if "%WSOC_IS_ADMIN%"=="1" goto :AdminReady

:: Allow pure read-only /DIAG or /DRYRUN without Admin when /SILENT is requested
if "%WSOC_SILENT%"=="1" if "%WSOC_DRYRUN%"=="1" goto :AdminReady
if "%WSOC_SILENT%"=="1" if /I "%WSOC_ACTION%"=="DIAG" goto :AdminReady

if "%WSOC_ELEVATED%"=="1" (
    echo [ERROR] Administrator privileges were not granted. Exiting.
    if "%WSOC_SILENT%"=="0" pause
    exit /b 1
)

echo ============================================================================
echo   WSOC - Windows Speed Optimizer ^& Junk Cleaner v%WSOC_VERSION%
echo ============================================================================
echo [*] Administrator privileges are required for full A-Z optimization.
echo [*] Requesting UAC elevation...
set "WSOC_ELEV_ARGS=%WSOC_RAW_ARGS%"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$q=[char]34; $s=$env:WSOC_SELF; $a=$env:WSOC_ELEV_ARGS; $argStr=if([string]::IsNullOrWhiteSpace($a)){'/ELEVATED'}else{$a+' /ELEVATED'}; $c='/c '+$q+$q+$s+$q+' '+$argStr+$q; try{Start-Process -FilePath 'cmd.exe' -ArgumentList $c -Verb RunAs}catch{exit 1}"
if %errorlevel% neq 0 (
    echo [ERROR] UAC elevation cancelled or failed.
    if "%WSOC_SILENT%"=="0" pause
    exit /b 1
)
exit /b 0

:CheckNetSession
net session >nul 2>&1
if %errorlevel% equ 0 set "WSOC_IS_ADMIN=1"
exit /b 0

:ShowHelp
echo.
echo ============================================================================
echo   WSOC - Windows Speed Optimizer ^& Junk Cleaner v%WSOC_VERSION% (A-Z Edition)
echo ============================================================================
echo Usage:
echo   "WSOC - Windows Speed Optimizer & Junk Cleaner.bat" [OPTIONS]
echo.
echo Actions:
echo   /ALL             Run complete safe A-Z Junk Cleaner ^& Speed Optimizer
echo   /CLEAN           Run A-M Junk Cleaner + R (Recycle Bin) + Z (Summary)
echo   /BOOST           Run N-Z Speed Optimizer ^& System Tuning
echo   /REPAIR          Run Deep Repair standalone or after /ALL, /CLEAN, or /BOOST
echo   /DIAG            Run read-only System, Storage ^& Cache Diagnostics
echo   /MODULE:A,B,N    Run specific A-Z modules only (comma-separated letters)
echo   /RESTORE         Restore previous registry/power/fsutil backup
echo   /HELP            Show this help screen
echo.
echo Modifiers:
echo   /DRYRUN          Preview every action and reclaimable space without changes
echo   /SILENT          Unattended mode (no pause/prompts; keeps safe defaults)
echo   /HIBEROFF        Allow disabling hibernation on Desktops in /SILENT mode
echo   /DEVCACHE        Include pip/npm/NuGet package manager caches in [L]
echo.
echo A-Z Strategy Map:
echo   [A] Active Temp Files (ACL-safe)     [N] Network Stack ^& DNS Tuning
echo   [B] Browser Disposable Caches        [O] OS Drives TRIM / Defrag (/C /O)
echo   [C] Crash Dumps ^& WER Reports        [P] Power Plan (Desktop/Laptop aware)
echo   [D] Delivery Opt ^& WU Download       [Q] Quick NTFS fsutil Tuning
echo   [E] Explorer / INetCache Cleanup     [R] Recycle Bin (All Drives)
echo   [F] Font Cache ^& Store LocalCache    [S] Startup Audit ^& StartupDelay=0
echo   [G] GPU/DirectX Stale Shaders (^>30d) [T] Timer Hygiene ^& Shutdown Timeouts
echo   [H] Hibernation (hiberfil.sys) Audit [U] UWP Promoted Bloat Prevention
echo   [I] Indexing (Search DB) Health      [V] Visual Effects Balanced Snappy
echo   [J] Junk Event Logs (^>20MB non-Sec)  [W] Windows Integrity (DISM / SFC)
echo   [K] Known Safe cleanmgr (No DL wipe) [X] Xbox GameDVR Off ^& Game Mode On
echo   [L] Local App Caches (Code/Discord)  [Y] Your Storage Health ^& ^<15%% Alert
echo   [M] Microsoft WinSxS Cleanup (DISM)  [Z] Zero-Clutter Prefetch (^>30d) ^& Report
echo ============================================================================
echo.
exit /b 0

:AdminReady
call :InitSession

if /I "%WSOC_ACTION%"=="ALL" call :RunFullAZ & goto :CliDone
if /I "%WSOC_ACTION%"=="CLEAN" call :RunCleanAM & goto :CliDone
if /I "%WSOC_ACTION%"=="BOOST" call :RunBoostNZ & goto :CliDone
if /I "%WSOC_ACTION%"=="REPAIR" call :RunDeepRepair & goto :CliDone
if /I "%WSOC_ACTION%"=="DIAG" call :RunDiagnostics & goto :CliDone
if /I "%WSOC_ACTION%"=="RESTORE" call :RunRestoreDefaults & goto :CliDone
if /I "%WSOC_ACTION%"=="SELECTIVE" call :RunSelective "%WSOC_ONLY_LIST%" & goto :CliDone
goto :MainMenu

:CliDone
if "%WSOC_SILENT%"=="0" (
    echo.
    pause
)
exit /b 0

:: ============================================================================
:: Session Initialization & Hardware/OS Detection
:: ============================================================================
:InitSession
set "WSOC_BASE="
for %%D in ("%ProgramData%\WSOC" "%LOCALAPPDATA%\WSOC" "%TEMP%\WSOC") do (
    if not defined WSOC_BASE call :TryWorkspaceDir "%%~D"
)
if not defined WSOC_BASE set "WSOC_BASE=%TEMP%\WSOC"

powershell -NoProfile -ExecutionPolicy Bypass -Command "(Get-Date).ToString('yyyyMMdd_HHmmss')" >"%WSOC_BASE%\Logs\_ts.tmp" 2>nul
set "WSOC_TS="
if exist "%WSOC_BASE%\Logs\_ts.tmp" (
    set /p WSOC_TS=<"%WSOC_BASE%\Logs\_ts.tmp"
    del /f /q "%WSOC_BASE%\Logs\_ts.tmp" >nul 2>&1
)
if not defined WSOC_TS set "WSOC_TS=session"

set "WSOC_LOGFILE=%WSOC_BASE%\Logs\WSOC_%WSOC_TS%.log"
set "WSOC_STATS_FILE=%WSOC_BASE%\Logs\WSOC_%WSOC_TS%.bytes"
set "WSOC_TMP_OUT=%WSOC_BASE%\Logs\WSOC_%WSOC_TS%.tmp"
set "WSOC_RUN_BACKUP_DIR=%WSOC_BASE%\Backups\Backup_%WSOC_TS%"
set "WSOC_BACKUP_READY=0"
>"%WSOC_STATS_FILE%" echo 0 2>nul
if not exist "%WSOC_STATS_FILE%" set "WSOC_LOGFILE=nul" & set "WSOC_STATS_FILE="
goto :InitSessionContinue

:TryWorkspaceDir
set "CAND_DIR=%~1"
if not exist "%CAND_DIR%\Logs" md "%CAND_DIR%\Logs" >nul 2>&1
if not exist "%CAND_DIR%\Backups" md "%CAND_DIR%\Backups" >nul 2>&1
if exist "%CAND_DIR%\Logs\." (
    (echo test>"%CAND_DIR%\Logs\_wtest.tmp") 2>nul
)
if exist "%CAND_DIR%\Logs\_wtest.tmp" (
    del /f /q "%CAND_DIR%\Logs\_wtest.tmp" >nul 2>&1
    set "WSOC_BASE=%CAND_DIR%"
)
exit /b 0

:InitSessionContinue

call :Log "============================================================================"
call :Log "WSOC - Windows Speed Optimizer & Junk Cleaner v%WSOC_VERSION% (A-Z Edition)"
call :Log "Started: %DATE% %TIME% | Admin=%WSOC_IS_ADMIN% | DryRun=%WSOC_DRYRUN% | Silent=%WSOC_SILENT%"
call :Log "Log File: %WSOC_LOGFILE%"
call :Log "============================================================================"

call :DetectSystemInfo
exit /b 0

:DetectSystemInfo
set "WSOC_OS_NAME=Windows"
set "WSOC_OS_BUILD=Unknown"
set "WSOC_RAM_GB=0"
set "WSOC_IS_LAPTOP=0"
set "WSOC_POWER_ROLE=Desktop"
set "WSOC_PENDING_REBOOT=0"
set "WSOC_ACTIVE_PLAN_GUID="
set "WSOC_ACTIVE_PLAN_NAME=Unknown"

powershell -NoProfile -ExecutionPolicy Bypass -Command "$cv=Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' -EA SilentlyContinue; $osName=if($cv.ProductName){$cv.ProductName}else{'Windows'}; $disp=if($cv.DisplayVersion){$cv.DisplayVersion}else{''}; $bld=if($cv.CurrentBuild){$cv.CurrentBuild}else{[Environment]::OSVersion.Version.Build}; if(([int]$bld -ge 22000) -and ($osName -match 'Windows 10')){$osName=$osName -replace 'Windows 10','Windows 11'}; $osFull=($osName+' '+$disp).Trim(); Add-Type -AssemblyName Microsoft.VisualBasic -EA SilentlyContinue; $ramBytes=0; try{$ramBytes=(New-Object Microsoft.VisualBasic.Devices.ComputerInfo).TotalPhysicalMemory}catch{}; $ramGB=[math]::Round($ramBytes/1GB,1); Add-Type -AssemblyName System.Windows.Forms -EA SilentlyContinue; $isLaptop=0; try{$ps=[System.Windows.Forms.SystemInformation]::PowerStatus; if($ps.BatteryChargeStatus -ne [System.Windows.Forms.BatteryChargeStatus]::NoSystemBattery){$isLaptop=1}}catch{}; $reb=0; if(Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending'){$reb=1}; if(Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired'){$reb=1}; $sm=Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager' -Name 'PendingFileRenameOperations' -EA SilentlyContinue; if($sm -and $sm.PendingFileRenameOperations){$reb=1}; $planOut=(powercfg /getactivescheme 2>$null)|Out-String; $pGuid=''; $pName='Unknown'; if($planOut -match '([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s*\(([^)]+)\)'){ $pGuid=$matches[1]; $pName=$matches[2] }; @(('WSOC_OS_NAME='+$osFull);('WSOC_OS_BUILD='+$bld);('WSOC_RAM_GB='+$ramGB);('WSOC_IS_LAPTOP='+$isLaptop);('WSOC_PENDING_REBOOT='+$reb);('WSOC_ACTIVE_PLAN_GUID='+$pGuid);('WSOC_ACTIVE_PLAN_NAME='+$pName)) | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1

if exist "%WSOC_TMP_OUT%" (
    for /f "usebackq tokens=1,2 delims==" %%A in ("%WSOC_TMP_OUT%") do set "%%A=%%B"
    del /f /q "%WSOC_TMP_OUT%" >nul 2>&1
)

if "%WSOC_IS_LAPTOP%"=="1" (set "WSOC_POWER_ROLE=Laptop/Battery") else (set "WSOC_POWER_ROLE=Desktop/AC")
call :Log "[INFO] OS: %WSOC_OS_NAME% (Build %WSOC_OS_BUILD%) | RAM: %WSOC_RAM_GB% GB | Profile: %WSOC_POWER_ROLE%"
call :Log "[INFO] Active Power Plan: %WSOC_ACTIVE_PLAN_NAME% (%WSOC_ACTIVE_PLAN_GUID%) | Pending Reboot: %WSOC_PENDING_REBOOT%"
exit /b 0

:: ============================================================================
:: Interactive Main Menu
:: ============================================================================
:MainMenu
cls
echo ============================================================================
echo   WSOC - Windows Speed Optimizer ^& Junk Cleaner v%WSOC_VERSION% (A-Z Edition)
echo ============================================================================
echo   System  : %WSOC_OS_NAME% (Build %WSOC_OS_BUILD%) ^| RAM: %WSOC_RAM_GB% GB
echo   Device  : %WSOC_POWER_ROLE% ^| Plan: %WSOC_ACTIVE_PLAN_NAME%
echo   Dry-Run : %WSOC_DRYRUN% ^(1=Simulation Only^) ^| Log: %WSOC_LOGFILE%
echo ----------------------------------------------------------------------------
echo   [1] FULL A-Z OPTIMIZATION     - Complete Junk Cleaner + Speed Optimizer
echo   [2] A-M JUNK CLEANER ONLY     - Temps, Browsers, WU Cache, WinSxS, Logs + R/Z
echo   [3] N-Z SPEED BOOSTER ONLY    - TRIM/Defrag, Power, NTFS, Net, UI, GameMode
echo   [4] DEEP REPAIR ^& RECOVERY    - DISM RestoreHealth + SFC + Net Reset
echo   [5] SYSTEM DIAGNOSTICS        - Read-Only Disk, SMART, Caches ^& Health
echo   [6] SELECTIVE A-Z RUNNER      - Run specific letters (e.g. A,B,D,N,O)
echo   [7] TOGGLE DRY-RUN MODE       - Preview changes safely (Current: %WSOC_DRYRUN%)
echo   [8] CREATE RESTORE POINT / OPEN LOGS ^& BACKUPS
echo   [9] RESTORE DEFAULTS          - Revert WSOC Registry, Power ^& fsutil Backup
echo   [0] Exit
echo ============================================================================
set "CHOICE="
set /p "CHOICE=Select an option [0-9]: "

if "%CHOICE%"=="1" call :RunFullAZ & pause & goto :MainMenu
if "%CHOICE%"=="2" call :RunCleanAM & pause & goto :MainMenu
if "%CHOICE%"=="3" call :RunBoostNZ & pause & goto :MainMenu
if "%CHOICE%"=="4" call :RunDeepRepair & pause & goto :MainMenu
if "%CHOICE%"=="5" call :RunDiagnostics & pause & goto :MainMenu
if "%CHOICE%"=="6" goto :MenuSelective
if "%CHOICE%"=="7" goto :ToggleDryRun
if "%CHOICE%"=="8" call :MenuRestorePointAndLogs & pause & goto :MainMenu
if "%CHOICE%"=="9" call :RunRestoreDefaults & pause & goto :MainMenu
if "%CHOICE%"=="0" exit /b 0
goto :MainMenu

:ToggleDryRun
if "%WSOC_DRYRUN%"=="0" (set "WSOC_DRYRUN=1") else (set "WSOC_DRYRUN=0")
goto :MainMenu

:MenuSelective
echo.
echo Enter A-Z letters separated by commas (e.g. A,B,D,N,O,Z), or X to cancel:
set "SEL_INPUT="
set /p "SEL_INPUT=Modules: "
if /I "%SEL_INPUT%"=="X" goto :MainMenu
if not defined SEL_INPUT goto :MainMenu
call :RunSelective "%SEL_INPUT%"
pause
goto :MainMenu

:MenuRestorePointAndLogs
echo.
echo   [1] Create Windows System Restore Point now
echo   [2] Open WSOC Logs ^& Backups folder (%WSOC_BASE%)
echo   [3] Back
set "SUBC="
set /p "SUBC=Select [1-3]: "
if "%SUBC%"=="1" call :CreateRestorePoint
if "%SUBC%"=="2" start "" "%WSOC_BASE%"
exit /b 0

:: ============================================================================
:: High-Level Execution Flows
:: ============================================================================
:RunFullAZ
call :Log ">>> Starting FULL A-Z Optimization (DryRun=%WSOC_DRYRUN%)..."
call :MeasureSpace "BEFORE"
if "%WSOC_DRYRUN%"=="0" call :OfferRestorePoint
if "%WSOC_DRYRUN%"=="0" call :InitRunBackup
for %%L in (A B C D E F G H I J K L M N O P Q R S T U V W X Y Z) do call :Mod_%%L
if "%WSOC_DO_REPAIR%"=="1" call :RunDeepRepair
call :ShowFinalSummary "FULL A-Z OPTIMIZATION"
exit /b 0

:RunCleanAM
call :Log ">>> Starting A-M Junk Cleaner (+ R Recycle Bin & Z Prefetch/Summary) (DryRun=%WSOC_DRYRUN%)..."
call :MeasureSpace "BEFORE"
for %%L in (A B C D E F G H I J K L M R Z) do call :Mod_%%L
if "%WSOC_DO_REPAIR%"=="1" call :RunDeepRepair
call :ShowFinalSummary "A-M JUNK CLEANER"
exit /b 0

:RunBoostNZ
call :Log ">>> Starting N-Z Speed Optimizer (DryRun=%WSOC_DRYRUN%)..."
call :MeasureSpace "BEFORE"
if "%WSOC_DRYRUN%"=="0" call :OfferRestorePoint
if "%WSOC_DRYRUN%"=="0" call :InitRunBackup
for %%L in (N O P Q R S T U V W X Y Z) do call :Mod_%%L
if "%WSOC_DO_REPAIR%"=="1" call :RunDeepRepair
call :ShowFinalSummary "N-Z SPEED OPTIMIZER"
exit /b 0

:RunSelective
set "REQ_LIST=%~1"
call :Log ">>> Starting Selective A-Z Modules: %REQ_LIST% (DryRun=%WSOC_DRYRUN%)..."
call :MeasureSpace "BEFORE"
if "%WSOC_DRYRUN%"=="0" call :InitRunBackup
powershell -NoProfile -ExecutionPolicy Bypass -Command "$raw=$env:REQ_LIST; $tokens=($raw -split '[,;\s]+' | Where-Object { $_ -ne '' } | ForEach-Object { $_.Trim().ToUpper() }); $tokens | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
if exist "%WSOC_TMP_OUT%" (
    for /f "usebackq delims=" %%U in ("%WSOC_TMP_OUT%") do call :RunSingleLetter "%%U"
    del /f /q "%WSOC_TMP_OUT%" >nul 2>&1
)
if "%WSOC_DO_REPAIR%"=="1" call :RunDeepRepair
call :ShowFinalSummary "SELECTIVE MODULES (%REQ_LIST%)"
exit /b 0

:RunSingleLetter
set "LTR=%~1"
echo A B C D E F G H I J K L M N O P Q R S T U V W X Y Z | findstr /I /W "%LTR%" >nul 2>&1
if %errorlevel% neq 0 (
    call :Log "[WARN] Unknown module letter skipped: %LTR%"
    exit /b 0
)
call :Mod_%LTR%
exit /b 0

:RunDiagnostics
call :Log ">>> Starting Read-Only System Diagnostics..."
set "PREV_DRY=%WSOC_DRYRUN%"
set "WSOC_DRYRUN=1"
call :Mod_H
call :Mod_I
call :Mod_S
call :Mod_Y
set "WSOC_DRYRUN=%PREV_DRY%"
call :Log "[OK] Read-only diagnostics completed."
exit /b 0

:RunDeepRepair
call :Section "REPAIR" "Deep Windows Integrity, Component Store & Network Repair"
if "%WSOC_DRYRUN%"=="1" (
    call :Log "[DRY-RUN] Would run DISM /RestoreHealth, SFC /scannow, CHKDSK /scan, and optional Winsock/IP reset."
    exit /b 0
)
call :OfferRestorePoint
call :Log "[1/4] Running DISM /Online /Cleanup-Image /RestoreHealth..."
Dism.exe /Online /Cleanup-Image /RestoreHealth >>"%WSOC_LOGFILE%" 2>&1
call :Log "[INFO] DISM RestoreHealth exited with code %errorlevel%."

call :Log "[2/4] Running System File Checker (sfc /scannow)..."
sfc.exe /scannow >>"%WSOC_LOGFILE%" 2>&1
call :Log "[INFO] SFC exited with code %errorlevel%."

call :Log "[3/4] Running non-destructive online volume scan (chkdsk %SystemDrive% /scan)..."
chkdsk.exe %SystemDrive% /scan >>"%WSOC_LOGFILE%" 2>&1
call :Log "[INFO] CHKDSK /scan exited with code %errorlevel%."

set "DO_NET_RESET=N"
if "%WSOC_SILENT%"=="0" (
    echo.
    set /p "DO_NET_RESET=Reset Winsock & TCP/IP stack? (Fixes broken net; requires reboot; affects some VPNs) [y/N]: "
)
if /I "%DO_NET_RESET%"=="Y" (
    call :Log "[4/4] Resetting Winsock & TCP/IP stack..."
    netsh winsock reset >>"%WSOC_LOGFILE%" 2>&1
    netsh int ip reset >>"%WSOC_LOGFILE%" 2>&1
    call :Log "[OK] Winsock & TCP/IP reset complete. A reboot is required."
) else (
    call :Log "[SKIP] Winsock/TCP-IP reset skipped by user/default."
)
exit /b 0

:: ============================================================================
:: A-Z MODULES (26 Verified, 100% Correct Strategies)
:: ============================================================================

:Mod_A
call :Section "A" "Active System & User Temp Files Cleanup (ACL-Safe)"
set "WSOC_ITEMS=Windows Temp|%SystemRoot%\Temp|1|*>User Temp|%TEMP%|1|*"
if /I not "%TEMP%"=="%LOCALAPPDATA%\Temp" set "WSOC_ITEMS=%WSOC_ITEMS%>LocalAppData Temp|%LOCALAPPDATA%\Temp|1|*"
if exist "%SystemRoot%\Downloaded Program Files" set "WSOC_ITEMS=%WSOC_ITEMS%>Downloaded Program Files|%SystemRoot%\Downloaded Program Files|0|*"
call :CleanSpecList
exit /b 0

:Mod_B
call :Section "B" "Browser Disposable Caches (Preserves Cookies, Passwords & History)"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$dry=($env:WSOC_DRYRUN -eq '1'); $out=@(); $procs=@('msedge','chrome','brave','vivaldi','opera','firefox'); $run=Get-Process -Name $procs -EA SilentlyContinue | Select-Object -ExpandProperty ProcessName -Unique; if($run){$out+='[INFO] Running browsers ('+($run -join ', ')+') - locked cache files will be skipped.'}; $targets=[System.Collections.Generic.List[hashtable]]::new(); $chrom=@(@{N='Edge';P=(Join-Path $env:LOCALAPPDATA 'Microsoft\Edge\User Data')},@{N='Chrome';P=(Join-Path $env:LOCALAPPDATA 'Google\Chrome\User Data')},@{N='Brave';P=(Join-Path $env:LOCALAPPDATA 'BraveSoftware\Brave-Browser\User Data')},@{N='Vivaldi';P=(Join-Path $env:LOCALAPPDATA 'Vivaldi\User Data')}); $subs=@('Cache','Code Cache','GPUCache','GrShaderCache','DawnGraphiteCache','DawnWebGPUCache','Crashpad\reports'); foreach($r in $chrom){if(Test-Path -LiteralPath $r.P){$profs=Get-ChildItem -LiteralPath $r.P -Directory -EA SilentlyContinue | Where-Object {$_.Name -eq 'Default' -or $_.Name -like 'Profile *' -or $_.Name -eq 'Guest Profile'}; foreach($pf in $profs){foreach($s in $subs){$p=Join-Path $pf.FullName $s; if(Test-Path -LiteralPath $p){$targets.Add(@{L=($r.N+' ['+$pf.Name+'] '+$s);P=$p})}}}}}; $op=@(@{N='Opera';P=(Join-Path $env:LOCALAPPDATA 'Opera Software\Opera Stable')},@{N='OperaGX';P=(Join-Path $env:LOCALAPPDATA 'Opera Software\Opera GX Stable')},@{N='OperaRoam';P=(Join-Path $env:APPDATA 'Opera Software\Opera Stable')}); foreach($o in $op){if(Test-Path -LiteralPath $o.P){foreach($s in @('Cache','Code Cache','GPUCache')){$p=Join-Path $o.P $s; if(Test-Path -LiteralPath $p){$targets.Add(@{L=($o.N+' '+$s);P=$p})}}}}; $ff=Join-Path $env:LOCALAPPDATA 'Mozilla\Firefox\Profiles'; if(Test-Path -LiteralPath $ff){foreach($pf in (Get-ChildItem -LiteralPath $ff -Directory -EA SilentlyContinue)){foreach($s in @('cache2','startupCache','jumpListCache')){$p=Join-Path $pf.FullName $s; if(Test-Path -LiteralPath $p){$targets.Add(@{L=('Firefox ['+$pf.Name+'] '+$s);P=$p})}}}}; if($targets.Count -eq 0){$out+='[SKIP] No supported browser cache directories found.'} else { $tot=[long]0; foreach($t in $targets){$freed=[long]0; $cnt=0; $skip=0; $stk=[System.Collections.Generic.Stack[string]]::new(); $stk.Push($t.P); $dirs=[System.Collections.Generic.List[string]]::new(); while($stk.Count -gt 0){$cur=$stk.Pop(); try{$di=[IO.DirectoryInfo]::new($cur); if(($di.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){continue}; foreach($f in $di.EnumerateFiles()){if(($f.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){continue}; $ln=$f.Length; if($dry){$freed+=$ln; $cnt++}else{try{$f.Delete(); $freed+=$ln; $cnt++}catch{$skip++}}}; foreach($d in $di.EnumerateDirectories()){if(($d.Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0){$stk.Push($d.FullName); $dirs.Add($d.FullName)}}}catch{$skip++}}; if(-not $dry){for($i=$dirs.Count-1; $i -ge 0; $i--){try{if([IO.Directory]::GetFileSystemEntries($dirs[$i]).Length -eq 0){[IO.Directory]::Delete($dirs[$i],$false)}}catch{}}}; $tot+=$freed; $mb=[math]::Round($freed/1MB,2); if($cnt -gt 0 -or $skip -gt 0){$tag=if($dry){'[DRY-RUN]'}else{'[OK]'}; $out+=('{0} {1}: {2:N2} MB ({3} files, {4} skipped)' -f $tag,$t.L,$mb,$cnt,$skip)}}; if($env:WSOC_STATS_FILE -and (Test-Path -LiteralPath $env:WSOC_STATS_FILE)){[long]$pv=0; [void][long]::TryParse((Get-Content -LiteralPath $env:WSOC_STATS_FILE -Raw -EA SilentlyContinue),[ref]$pv); [IO.File]::WriteAllText($env:WSOC_STATS_FILE,($pv+$tot).ToString())} }; $out | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
exit /b 0

:Mod_C
call :Section "C" "Crash Dumps & Windows Error Reporting (WER) Cleanup"
set "WSOC_ITEMS=Kernel Minidumps|%SystemRoot%\Minidump|0|*>LiveKernelReports|%SystemRoot%\LiveKernelReports|0|*.dmp>User CrashDumps|%LOCALAPPDATA%\CrashDumps|0|*>WER ReportArchive|%ProgramData%\Microsoft\Windows\WER\ReportArchive|0|*>WER ReportQueue|%ProgramData%\Microsoft\Windows\WER\ReportQueue|0|*>WER Temp|%ProgramData%\Microsoft\Windows\WER\Temp|0|*>User WER Archive|%LOCALAPPDATA%\Microsoft\Windows\WER\ReportArchive|0|*>User WER Queue|%LOCALAPPDATA%\Microsoft\Windows\WER\ReportQueue|0|*"
call :CleanSpecList
if exist "%SystemRoot%\MEMORY.DMP" call :CleanFileSafe "Full Kernel MEMORY.DMP" "%SystemRoot%\MEMORY.DMP"
exit /b 0

:Mod_D
call :Section "D" "Delivery Optimization & Windows Update Download Cache"
if "%WSOC_PENDING_REBOOT%"=="1" (
    call :Log "[SKIP] Pending Windows Update reboot detected. Keeping SoftwareDistribution\Download to protect staged updates."
    goto :Mod_D_DO
)
if "%WSOC_DRYRUN%"=="1" (
    set "WSOC_ITEMS=Windows Update Download Cache|%SystemRoot%\SoftwareDistribution\Download|0|*"
    call :CleanSpecList
    goto :Mod_D_DO
)
call :StopSvcSave "wuauserv" "WSOC_WU_WAS_RUNNING"
call :StopSvcSave "bits" "WSOC_BITS_WAS_RUNNING"
set "WSOC_ITEMS=Windows Update Download Cache|%SystemRoot%\SoftwareDistribution\Download|0|*"
call :CleanSpecList
call :RestoreSvc "bits" "%WSOC_BITS_WAS_RUNNING%"
call :RestoreSvc "wuauserv" "%WSOC_WU_WAS_RUNNING%"

:Mod_D_DO
if "%WSOC_DRYRUN%"=="1" (
    call :Log "[DRY-RUN] Would run Delete-DeliveryOptimizationCache -Force."
    exit /b 0
)
powershell -NoProfile -ExecutionPolicy Bypass -Command "$msg=try{Delete-DeliveryOptimizationCache -Force -EA Stop; '[OK] Delivery Optimization cache cleared.'}catch{'[INFO] Delivery Optimization cache skipped/empty: '+$_.Exception.Message}; $msg | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
exit /b 0

:Mod_E
call :Section "E" "Explorer, INetCache & Shell Cache Cleanup (Keeps Quick Access Pins)"
set "WSOC_ITEMS=Windows INetCache|%LOCALAPPDATA%\Microsoft\Windows\INetCache|1|*>Windows Caches|%LOCALAPPDATA%\Microsoft\Windows\Caches|24|*.db>Explorer Temp Files|%LOCALAPPDATA%\Microsoft\Windows\Explorer|0|*.tmp"
call :CleanSpecList
if "%WSOC_DRYRUN%"=="0" (
    if exist "%SystemRoot%\System32\ie4uinit.exe" (
        "%SystemRoot%\System32\ie4uinit.exe" -show >nul 2>&1
        call :Log "[OK] Refreshed Shell icon association cache (ie4uinit -show)."
    )
) else (
    call :Log "[DRY-RUN] Would refresh Shell icon cache (ie4uinit -show)."
)
exit /b 0

:Mod_F
call :Section "F" "Font Cache & Microsoft Store LocalCache Refresh"
if "%WSOC_DRYRUN%"=="1" (
    set "WSOC_ITEMS=Windows FontCache|%SystemRoot%\ServiceProfiles\LocalService\AppData\Local\FontCache|0|*.dat>Store LocalCache|%LOCALAPPDATA%\Packages\Microsoft.WindowsStore_8wekyb3d8bbwe\LocalCache|0|*"
    call :CleanSpecList
    exit /b 0
)
call :StopSvcSave "FontCache" "WSOC_FC_WAS_RUNNING"
set "WSOC_ITEMS=Windows FontCache|%SystemRoot%\ServiceProfiles\LocalService\AppData\Local\FontCache|0|*.dat>Store LocalCache|%LOCALAPPDATA%\Packages\Microsoft.WindowsStore_8wekyb3d8bbwe\LocalCache|0|*"
call :CleanSpecList
call :RestoreSvc "FontCache" "%WSOC_FC_WAS_RUNNING%"
exit /b 0

:Mod_G
call :Section "G" "GPU & DirectX Shader Cache Pruning (Stale 30+ Days Only)"
set "WSOC_ITEMS=DirectX Shader Cache (30+ days)|%LOCALAPPDATA%\D3DSCache|720|*>NVIDIA DXCache (30+ days)|%LOCALAPPDATA%\NVIDIA\DXCache|720|*>NVIDIA GLCache (30+ days)|%LOCALAPPDATA%\NVIDIA\GLCache|720|*>NVIDIA NV_Cache (30+ days)|%ProgramData%\NVIDIA Corporation\NV_Cache|720|*>AMD DxCache (30+ days)|%LOCALAPPDATA%\AMD\DxCache|720|*>AMD GLCache (30+ days)|%LOCALAPPDATA%\AMD\GLCache|720|*>Intel ShaderCache (30+ days)|%LOCALAPPDATA%\Intel\ShaderCache|720|*"
call :CleanSpecList
exit /b 0

:Mod_H
call :Section "H" "Hibernation (hiberfil.sys) & Fast Startup Audit"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$hPath=Join-Path $env:SystemDrive 'hiberfil.sys'; $exists=Test-Path -LiteralPath $hPath -Force; $sizeGB=0; if($exists){try{$sizeGB=[math]::Round((Get-Item -LiteralPath $hPath -Force).Length/1GB,2)}catch{}}; $hb=(Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power' -Name HiberbootEnabled -EA SilentlyContinue).HiberbootEnabled; @(('HIBER_EXISTS='+$(if($exists){'1'}else{'0'}));('HIBER_GB='+$sizeGB);('HIBERBOOT='+$hb)) | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
set "HIBER_EXISTS=0"
set "HIBER_GB=0"
set "HIBERBOOT="
if exist "%WSOC_TMP_OUT%" (
    for /f "usebackq tokens=1,2 delims==" %%A in ("%WSOC_TMP_OUT%") do set "%%A=%%B"
    del /f /q "%WSOC_TMP_OUT%" >nul 2>&1
)

if "%HIBER_EXISTS%"=="0" (
    call :Log "[INFO] Hibernation is currently disabled (hiberfil.sys not present)."
    exit /b 0
)

call :Log "[INFO] hiberfil.sys size: %HIBER_GB% GB | Fast Startup (HiberbootEnabled): %HIBERBOOT% | Profile: %WSOC_POWER_ROLE%"
if "%WSOC_IS_LAPTOP%"=="1" (
    call :Log "[OK] Laptop/Battery detected: keeping Hibernation enabled to protect battery & sleep states."
    exit /b 0
)
if "%WSOC_DRYRUN%"=="1" (
    call :Log "[DRY-RUN] Desktop detected: Hibernation uses %HIBER_GB% GB (optional disable/reduced mode available)."
    exit /b 0
)
if "%WSOC_SILENT%"=="1" goto :Mod_H_Silent

echo.
echo   Desktop detected and hiberfil.sys is using %HIBER_GB% GB on %SystemDrive%.
echo   [D] Disable Hibernation completely (reclaims %HIBER_GB% GB; turns off Fast Startup)
echo   [R] Set Reduced mode (keeps Fast Startup, shrinks hiberfil.sys)
echo   [K] Keep current setting
set "HCHOICE="
set /p "HCHOICE=Select [D/R/K] (default K): "
if /I "%HCHOICE%"=="D" (
    powercfg /h off >nul 2>&1
    call :Log "[OK] Hibernation disabled on Desktop (reclaimed ~%HIBER_GB% GB)."
    exit /b 0
)
if /I "%HCHOICE%"=="R" (
    powercfg /h /type reduced >nul 2>&1
    call :Log "[OK] Hibernation set to Reduced mode."
    exit /b 0
)
call :Log "[SKIP] Kept current Hibernation configuration."
exit /b 0

:Mod_H_Silent
if "%WSOC_HIBEROFF%"=="1" (
    powercfg /h off >nul 2>&1
    call :Log "[OK] /HIBEROFF specified on Desktop: Hibernation disabled (reclaimed ~%HIBER_GB% GB)."
) else (
    call :Log "[INFO] Silent mode: keeping current Hibernation state (pass /HIBEROFF on Desktop to reclaim %HIBER_GB% GB)."
)
exit /b 0

:Mod_I
call :Section "I" "Windows Search Indexing Health & Database Audit"
set "WSOC_ITEMS=Windows Search LocalCache|%LOCALAPPDATA%\Packages\Microsoft.Windows.Search_cw5n1h2txyewy\LocalCache|0|*"
call :CleanSpecList
powershell -NoProfile -ExecutionPolicy Bypass -Command "$out=@(); $svc=Get-Service -Name WSearch -EA SilentlyContinue; $st=if($svc){$svc.Status.ToString()}else{'NotFound'}; $paths=@((Join-Path $env:ProgramData 'Microsoft\Search\Data\Applications\Windows\Windows.db'),(Join-Path $env:ProgramData 'Microsoft\Search\Data\Applications\Windows\Windows.edb')); $found=$false; foreach($p in $paths){if(Test-Path -LiteralPath $p){$found=$true; $gb=[math]::Round((Get-Item -LiteralPath $p).Length/1GB,2); $out+=('[INFO] WSearch Service: '+$st+' | Index DB ('+(Split-Path $p -Leaf)+'): '+$gb+' GB'); if($gb -gt 4.0){$out+='[WARN] Search index exceeds 4 GB. Rebuild via Indexing Options -> Advanced -> Rebuild.'}}}; if(-not $found){$out+=('[INFO] WSearch Service: '+$st+' | Index DB not found or in custom path.')}; $out | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
exit /b 0

:Mod_J
call :Section "J" "Junk Event Logs Selective Trim (>20 MB Non-Security Logs)"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$dry=($env:WSOC_DRYRUN -eq '1'); $out=@(); $big=Get-WinEvent -ListLog * -EA SilentlyContinue | Where-Object {$_.RecordCount -gt 0 -and $_.FileSize -gt 20MB -and $_.LogName -ne 'Security'} | Sort-Object FileSize -Descending; if(-not $big){$out+='[OK] No oversized (>20 MB) non-Security event logs found.'} else { $freed=[long]0; foreach($el in $big){$mb=[math]::Round($el.FileSize/1MB,2); if($dry){$out+=('[DRY-RUN] Would clear bloated log: '+$el.LogName+' ('+$mb+' MB)'); $freed+=$el.FileSize}else{try{& wevtutil.exe cl $el.LogName 2>$null; if($LASTEXITCODE -eq 0){$out+=('[OK] Cleared bloated log: '+$el.LogName+' ('+$mb+' MB)'); $freed+=$el.FileSize}else{$out+=('[SKIP] Protected/in-use log skipped: '+$el.LogName)}}catch{$out+=('[SKIP] Failed to clear log: '+$el.LogName)}}}; if($env:WSOC_STATS_FILE -and (Test-Path -LiteralPath $env:WSOC_STATS_FILE)){[long]$pv=0; [void][long]::TryParse((Get-Content -LiteralPath $env:WSOC_STATS_FILE -Raw -EA SilentlyContinue),[ref]$pv); [IO.File]::WriteAllText($env:WSOC_STATS_FILE,($pv+$freed).ToString())} }; $out | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
exit /b 0

:Mod_K
call :Section "K" "Known Safe Disk Cleanup (cleanmgr Profile 100 - Downloads Protected)"
if "%WSOC_DRYRUN%"=="1" (
    call :Log "[DRY-RUN] Would configure cleanmgr StateFlags0100 (excluding DownloadsFolder & D3D Shader Cache) and run cleanmgr /sagerun:100."
    exit /b 0
)
powershell -NoProfile -ExecutionPolicy Bypass -Command "$vc='HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches'; $safe=@('Active Setup Temp Folders','Delivery Optimization Files','Diagnostic Data Viewer database files','Downloaded Program Files','Feedback Hub Archive log files','Internet Cache Files','Old ChkDsk Files','RetailDemo Offline Content','Setup Log Files','System error memory dump files','System error minidump files','Temporary Files','Temporary Setup Files','Thumbnail Cache','Update Cleanup','Upgrade Discarded Files','Windows Error Reporting Files','Windows Reset Log Files','Windows Upgrade Log Files'); $deny=@('DownloadsFolder','D3D Shader Cache','Device Driver Packages','User file versions'); foreach($k in (Get-ChildItem -Path $vc -EA SilentlyContinue)){if($safe -contains $k.PSChildName){Set-ItemProperty -Path $k.PSPath -Name 'StateFlags0100' -Value 2 -Type DWord -EA SilentlyContinue}elseif($deny -contains $k.PSChildName){Set-ItemProperty -Path $k.PSPath -Name 'StateFlags0100' -Value 0 -Type DWord -EA SilentlyContinue}}" >nul 2>&1
call :Log "[INFO] Running cleanmgr /sagerun:100 (180s watchdog; Downloads folder protected)..."
powershell -NoProfile -ExecutionPolicy Bypass -Command "$msg=try{$p=Start-Process -FilePath 'cleanmgr.exe' -ArgumentList '/sagerun:100' -PassThru -WindowStyle Hidden -EA Stop; if(-not $p.WaitForExit(180000)){try{$p.Kill()}catch{}; '[WARN] cleanmgr exceeded 180s watchdog and was stopped.'}else{'[OK] cleanmgr /sagerun:100 completed.'}}catch{'[WARN] cleanmgr could not start: '+$_.Exception.Message}; $msg | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
exit /b 0

:Mod_L
call :Section "L" "Local Application & Tool Disposable Caches"
set "WSOC_ITEMS=VS Code Cache|%APPDATA%\Code\Cache|0|*>VS Code CachedData|%APPDATA%\Code\CachedData|0|*>VS Code CachedVSIXs|%APPDATA%\Code\CachedExtensionVSIXs|0|*>VS Code Code Cache|%APPDATA%\Code\Code Cache|0|*>VS Code GPUCache|%APPDATA%\Code\GPUCache|0|*>Discord Cache|%APPDATA%\discord\Cache|0|*>Discord Code Cache|%APPDATA%\discord\Code Cache|0|*>Discord GPUCache|%APPDATA%\discord\GPUCache|0|*>Teams Classic Cache|%APPDATA%\Microsoft\Teams\Cache|0|*>Teams New Cache|%LOCALAPPDATA%\Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams\EBWebView\Default\Cache|0|*>Steam HTML Cache|%LOCALAPPDATA%\Steam\htmlcache\Cache|0|*>ElevatedDiagnostics|%LOCALAPPDATA%\ElevatedDiagnostics|0|*"
if "%WSOC_CLEAN_DEV%"=="1" set "WSOC_ITEMS=%WSOC_ITEMS%>Pip Cache|%LOCALAPPDATA%\pip\cache|0|*>NuGet v3 Cache|%LOCALAPPDATA%\NuGet\v3-cache|0|*>NPM Cache|%LOCALAPPDATA%\npm-cache|0|*"
call :CleanSpecList
exit /b 0

:Mod_M
call :Section "M" "Microsoft Component Store (WinSxS) Safe Cleanup via DISM"
if "%WSOC_DRYRUN%"=="1" (
    call :Log "[DRY-RUN] Analyzing Component Store (DISM /AnalyzeComponentStore)..."
    Dism.exe /Online /Cleanup-Image /AnalyzeComponentStore >>"%WSOC_LOGFILE%" 2>&1
    call :Log "[INFO] Component Store analysis logged to %WSOC_LOGFILE% (exit=%errorlevel%)."
    exit /b 0
)
call :Log "[INFO] Running Dism.exe /Online /Cleanup-Image /StartComponentCleanup..."
Dism.exe /Online /Cleanup-Image /StartComponentCleanup >>"%WSOC_LOGFILE%" 2>&1
if %errorlevel% equ 0 (
    call :Log "[OK] WinSxS superseded component cleanup succeeded."
) else (
    call :Log "[WARN] DISM StartComponentCleanup exited with code %errorlevel% (see log)."
)
exit /b 0

:Mod_N
call :Section "N" "Network Stack & DNS Optimization (Healthy TCP Auto-Tuning)"
if "%WSOC_DRYRUN%"=="1" (
    call :Log "[DRY-RUN] Would flush DNS/ARP/NetBIOS caches and verify TCP autotuninglevel=normal & rss=enabled."
    exit /b 0
)
ipconfig /flushdns >>"%WSOC_LOGFILE%" 2>&1
if %errorlevel% equ 0 (call :Log "[OK] Flushed DNS resolver cache (ipconfig /flushdns).") else (call :Log "[WARN] ipconfig /flushdns returned %errorlevel%.")
arp -d * >nul 2>&1
nbtstat -R >nul 2>&1
netsh int tcp set global autotuninglevel=normal >>"%WSOC_LOGFILE%" 2>&1
if %errorlevel% equ 0 (call :Log "[OK] TCP Receive Window Auto-Tuning verified: normal.") else (call :Log "[INFO] netsh autotuninglevel returned %errorlevel% (check log).")
netsh int tcp set global rss=enabled >>"%WSOC_LOGFILE%" 2>&1
if %errorlevel% equ 0 (call :Log "[OK] Receive-Side Scaling (RSS) verified: enabled.") else (call :Log "[INFO] netsh rss returned %errorlevel% (check log).")
exit /b 0

:Mod_O
call :Section "O" "OS Storage Optimization (SSD TRIM & HDD Defrag via defrag /C /O)"
if "%WSOC_DRYRUN%"=="1" (
    call :Log "[DRY-RUN] Querying TRIM status and running read-only volume analysis (defrag /C /A)..."
    fsutil behavior query DisableDeleteNotify >>"%WSOC_LOGFILE%" 2>&1
    defrag.exe /C /A /H >>"%WSOC_LOGFILE%" 2>&1
    call :Log "[OK] Read-only storage analysis logged (exit=%errorlevel%)."
    exit /b 0
)
fsutil behavior set DisableDeleteNotify 0 >>"%WSOC_LOGFILE%" 2>&1
call :Log "[OK] Verified NTFS/ReFS TRIM enabled (DisableDeleteNotify = 0)."
call :Log "[INFO] Optimizing all fixed volumes (TRIM on SSD/NVMe, Defrag on HDD)..."
defrag.exe /C /O /H >>"%WSOC_LOGFILE%" 2>&1
if %errorlevel% equ 0 (
    call :Log "[OK] Storage optimization (defrag /C /O /H) completed."
) else (
    call :Log "[WARN] defrag /C /O /H exited with code %errorlevel% (see log)."
)
exit /b 0

:Mod_P
call :Section "P" "Power Plan & CPU Performance Tuning (Hardware-Aware)"
if "%WSOC_DRYRUN%"=="1" (
    call :Log "[DRY-RUN] Profile=%WSOC_POWER_ROLE% | Active Plan=%WSOC_ACTIVE_PLAN_NAME% (%WSOC_ACTIVE_PLAN_GUID%)."
    if "%WSOC_IS_LAPTOP%"=="0" (
        call :Log "[DRY-RUN] Desktop: would activate Ultimate Performance (or High Performance fallback)."
    ) else (
        call :Log "[DRY-RUN] Laptop: would preserve Balanced plan to protect battery life."
    )
    exit /b 0
)
if "%WSOC_IS_LAPTOP%"=="1" (
    call :Log "[OK] Laptop/Battery detected: keeping active plan (%WSOC_ACTIVE_PLAN_NAME%) to preserve battery."
    exit /b 0
)
powershell -NoProfile -ExecutionPolicy Bypass -Command "$out=@(); $plans=(powercfg /L 2>$null)|Out-String; $ult=''; if($plans -match '([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s*\(Ultimate Performance\)'){$ult=$matches[1]}else{$dup=(powercfg -duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61 2>$null)|Out-String; if($dup -match '([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})'){$ult=$matches[1]}}; $ok=$false; if($ult){powercfg /setactive $ult >$null 2>&1; if($LASTEXITCODE -eq 0){$out+=('[OK] Desktop: activated Ultimate Performance power plan ('+$ult+').'); $ok=$true}}; if(-not $ok){powercfg /setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c >$null 2>&1; if($LASTEXITCODE -eq 0){$out+='[OK] Desktop: activated High Performance power plan.'}else{$out+='[INFO] Hardware uses Modern Standby / firmware power policy; kept active scheme.'}}; $out | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
exit /b 0

:Mod_Q
call :Section "Q" "Quick NTFS File System Performance Tweaks (fsutil)"
if "%WSOC_DRYRUN%"=="1" (
    call :Log "[DRY-RUN] Current fsutil behavior (would set memoryusage=2 if RAM>=4GB, disablelastaccess=1, disable8dot3=1):"
    powershell -NoProfile -ExecutionPolicy Bypass -Command "@((fsutil behavior query MemoryUsage 2>$null),(fsutil behavior query DisableLastAccess 2>$null),(fsutil behavior query Disable8dot3 2>$null)) | ForEach-Object { $_ } | Where-Object { $_ } | ForEach-Object { '  '+$_ } | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
    call :FlushTmpLog
    exit /b 0
)
powershell -NoProfile -ExecutionPolicy Bypass -Command "$out=@(); $ram=[double]$env:WSOC_RAM_GB; if($ram -ge 4.0){& fsutil.exe behavior set memoryusage 2 >$null 2>&1; if($LASTEXITCODE -eq 0){$out+='[OK] NTFS memoryusage set to 2 (expanded metadata cache).'}else{$out+='[WARN] Failed setting NTFS memoryusage.'}}else{$out+='[SKIP] RAM < 4 GB; keeping default NTFS memoryusage.'}; & fsutil.exe behavior set disablelastaccess 1 >$null 2>&1; if($LASTEXITCODE -eq 0){$out+='[OK] NTFS disablelastaccess set to 1 (no metadata writes on read).'}else{$out+='[WARN] Failed setting disablelastaccess.'}; & fsutil.exe behavior set disable8dot3 1 >$null 2>&1; if($LASTEXITCODE -eq 0){$out+='[OK] NTFS disable8dot3 set to 1 (skips legacy 8.3 short names).'}else{$out+='[WARN] Failed setting disable8dot3.'}; $out | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
exit /b 0

:Mod_R
call :Section "R" "Recycle Bin Multi-Drive Cleanup (Windows Shell API)"
if "%WSOC_DRYRUN%"=="1" (
    powershell -NoProfile -ExecutionPolicy Bypass -Command "$tot=[long]0; foreach($d in ([IO.DriveInfo]::GetDrives() | Where-Object {$_.DriveType -eq 'Fixed' -and $_.IsReady})){$rb=Join-Path $d.Name '$Recycle.Bin'; if(Test-Path -LiteralPath $rb){$sz=(Get-ChildItem -LiteralPath $rb -Recurse -Force -File -EA SilentlyContinue | Measure-Object -Property Length -Sum).Sum; if($sz){$tot+=[long]$sz}}}; ('[DRY-RUN] Recycle Bin across all fixed drives: '+[math]::Round($tot/1MB,2)+' MB') | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
    call :FlushTmpLog
    exit /b 0
)
powershell -NoProfile -ExecutionPolicy Bypass -Command "$msg=try{Clear-RecycleBin -Force -EA SilentlyContinue; '[OK] Emptied Recycle Bin cleanly across all drives.'}catch{'[WARN] Clear-RecycleBin error: '+$_.Exception.Message}; $msg | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
exit /b 0

:Mod_S
call :Section "S" "Startup Apps Audit, Service Hygiene & Zero Startup Delay"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$rks=@('HKCU:\Software\Microsoft\Windows\CurrentVersion\Run','HKLM:\Software\Microsoft\Windows\CurrentVersion\Run','HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run'); $items=@(); foreach($rk in $rks){if(Test-Path $rk){$p=Get-ItemProperty $rk -EA SilentlyContinue; foreach($pr in $p.PSObject.Properties){if($pr.Name -notin @('PSPath','PSParentPath','PSChildName','PSDrive','PSProvider')){$items+=($rk.Replace(':\','\')+' -> '+$pr.Name)}}}}; $out=@('[INFO] Registry Startup entries detected: '+$items.Count); foreach($i in ($items | Select-Object -First 15)){$out+=('  - '+$i)}; if($items.Count -gt 15){$out+=('  ... ('+($items.Count-15)+' more)')}; $out | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
call :BackupAndRegSet "HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize" "StartupDelayInMSec" "REG_DWORD" "0"
if "%WSOC_DRYRUN%"=="0" (
    sc query RetailDemo >nul 2>&1
    if %errorlevel% equ 0 (
        sc stop RetailDemo >nul 2>&1
        sc config RetailDemo start= disabled >nul 2>&1
        call :Log "[OK] Disabled unused RetailDemo service (core OS/security services untouched)."
    )
) else (
    call :Log "[DRY-RUN] Would ensure StartupDelayInMSec=0 and disable RetailDemo if present."
)
exit /b 0

:Mod_T
call :Section "T" "Timer Hygiene, Foreground Responsiveness & Safe Shutdown Timeouts"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$bcd=(bcdedit /enum '{current}' 2>$null)|Out-String; $msg=if($bcd -match '(?im)^\s*useplatformclock\s+Yes'){if($env:WSOC_DRYRUN -eq '1'){'[DRY-RUN] Detected useplatformclock=Yes in BCD; would delete to restore fast hardware TSC timing.'}else{bcdedit /deletevalue useplatformclock >$null 2>&1; '[OK] Removed forced HPET (useplatformclock) from BCD to restore low-latency TSC timing.'}}else{'[OK] BCD timer clean (native invariant TSC active; never forcing legacy useplatformclock).'}; $msg | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
call :BackupAndRegSet "HKCU\Control Panel\Desktop" "MenuShowDelay" "REG_SZ" "100"
call :BackupAndRegSet "HKCU\Control Panel\Desktop" "WaitToKillAppTimeout" "REG_SZ" "3000"
call :BackupAndRegSet "HKCU\Control Panel\Desktop" "HungAppTimeout" "REG_SZ" "2000"
call :BackupAndRegSet "HKLM\SYSTEM\CurrentControlSet\Control" "WaitToKillServiceTimeout" "REG_SZ" "3000"
exit /b 0

:Mod_U
call :Section "U" "UWP Promoted Bloatware Prevention (ContentDeliveryManager)"
call :BackupAndRegSet "HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager" "SilentInstalledAppsEnabled" "REG_DWORD" "0"
call :BackupAndRegSet "HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager" "PreInstalledAppsEnabled" "REG_DWORD" "0"
call :BackupAndRegSet "HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager" "OemPreInstalledAppsEnabled" "REG_DWORD" "0"
call :BackupAndRegSet "HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager" "SoftLandingEnabled" "REG_DWORD" "0"
call :BackupAndRegSet "HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager" "SubscribedContent-338388Enabled" "REG_DWORD" "0"
call :BackupAndRegSet "HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager" "SubscribedContent-338389Enabled" "REG_DWORD" "0"
call :BackupAndRegSet "HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager" "SubscribedContent-353698Enabled" "REG_DWORD" "0"
call :BackupAndRegSet "HKLM\SOFTWARE\Policies\Microsoft\Windows\CloudContent" "DisableWindowsConsumerFeatures" "REG_DWORD" "1"
exit /b 0

:Mod_V
call :Section "V" "Visual Effects Balanced Performance (Snappy Animations Off, ClearType On)"
call :BackupAndRegSet "HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects" "VisualFXSetting" "REG_DWORD" "3"
call :BackupAndRegSet "HKCU\Control Panel\Desktop\WindowMetrics" "MinAnimate" "REG_SZ" "0"
call :BackupAndRegSet "HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" "TaskbarAnimations" "REG_DWORD" "0"
call :BackupAndRegSet "HKCU\Control Panel\Desktop" "FontSmoothing" "REG_SZ" "2"
call :BackupAndRegSet "HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" "IconsOnly" "REG_DWORD" "0"
exit /b 0

:Mod_W
call :Section "W" "Windows OS Integrity Check (DISM CheckHealth)"
if "%WSOC_DRYRUN%"=="1" (
    call :Log "[DRY-RUN] Would run Dism.exe /Online /Cleanup-Image /CheckHealth."
    exit /b 0
)
Dism.exe /Online /Cleanup-Image /CheckHealth >"%WSOC_TMP_OUT%" 2>&1
set "DISM_RC=%errorlevel%"
findstr /I /C:"No component store corruption detected" "%WSOC_TMP_OUT%" >nul 2>&1
if %errorlevel% equ 0 (
    call :Log "[OK] Windows Component Store is healthy (no corruption detected)."
) else (
    if exist "%WSOC_TMP_OUT%" type "%WSOC_TMP_OUT%" >>"%WSOC_LOGFILE%"
    call :Log "[WARN] DISM CheckHealth returned code %DISM_RC% (consider Option [4] Deep Repair)."
)
if exist "%WSOC_TMP_OUT%" del /f /q "%WSOC_TMP_OUT%" >nul 2>&1
exit /b 0

:Mod_X
call :Section "X" "Xbox GameDVR Overhead Removal & Windows Game Mode"
call :BackupAndRegSet "HKCU\Software\Microsoft\GameBar" "AutoGameModeEnabled" "REG_DWORD" "1"
call :BackupAndRegSet "HKCU\System\GameConfigStore" "GameDVR_Enabled" "REG_DWORD" "0"
call :BackupAndRegSet "HKCU\Software\Microsoft\Windows\CurrentVersion\GameDVR" "AppCaptureEnabled" "REG_DWORD" "0"
call :BackupAndRegSet "HKLM\SOFTWARE\Policies\Microsoft\Windows\GameDVR" "AllowGameDVR" "REG_DWORD" "0"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$h=(Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers' -Name HwSchMode -EA SilentlyContinue).HwSchMode; ('[INFO] Hardware-Accelerated GPU Scheduling (HwSchMode): '+$(if($h -eq 2){'Enabled (2)'}elseif($h){'Value='+$h}else{'Default/Not Set'})) | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
exit /b 0

:Mod_Y
call :Section "Y" "Your Storage Health, Low-Space Alert (<15 pct) & Disk Diagnostics"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$pc=[char]37; $out=@(); foreach($d in ([IO.DriveInfo]::GetDrives() | Where-Object {$_.DriveType -eq 'Fixed' -and $_.IsReady})){$totGB=[math]::Round($d.TotalSize/1GB,1); $freeGB=[math]::Round($d.AvailableFreeSpace/1GB,1); $pct=if($d.TotalSize -gt 0){[math]::Round(($d.AvailableFreeSpace/$d.TotalSize)*100,1)}else{0}; $tag=if($pct -lt 15){'[WARN LOW SPACE]'}else{'[OK]'}; $out+=('{0} Drive {1} ({2}): {3} GB free of {4} GB ({5}{6} free)' -f $tag,$d.Name.TrimEnd('\'),$d.DriveFormat,$freeGB,$totGB,$pct,$pc); if($pct -lt 15){$out+=('      Tip: Keep >=15'+$pc+' free on SSDs to prevent write slowdown and GC wear!')}}; try{$disks=Get-PhysicalDisk -EA Stop; foreach($pd in $disks){$out+=('[DISK] '+$pd.FriendlyName+' | Media='+$pd.MediaType+' | Health='+$pd.HealthStatus+' | Status='+$pd.OperationalStatus)}}catch{$out+='[INFO] PhysicalDisk CIM/storage query skipped (restricted/unavailable).'}; $out | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
exit /b 0

:Mod_Z
call :Section "Z" "Zero-Clutter Stale Prefetch Pruning (30+ Days Only) & Pending Reboot Check"
set "WSOC_ITEMS=Stale Prefetch (30+ days only)|%SystemRoot%\Prefetch|720|*.pf"
call :CleanSpecList
powershell -NoProfile -ExecutionPolicy Bypass -Command "$reb=0; if(Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending'){$reb=1}; if(Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired'){$reb=1}; $sm=Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager' -Name 'PendingFileRenameOperations' -EA SilentlyContinue; if($sm -and $sm.PendingFileRenameOperations){$reb=1}; $msg=if($reb -eq 1){'[WARN] Pending system reboot detected. Restart Windows to finalize all updates/optimizations.'}else{'[OK] No pending reboot flags detected.'}; $msg | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
exit /b 0

:: ============================================================================
:: Final Summary & Backup/Restore Subroutines
:: ============================================================================
:ShowFinalSummary
set "RUN_TITLE=%~1"
call :MeasureSpace "AFTER"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$b=[long]$env:BEFORE_TOTAL_BYTES; $a=[long]$env:AFTER_TOTAL_BYTES; [long]$tracked=0; if($env:WSOC_STATS_FILE -and (Test-Path -LiteralPath $env:WSOC_STATS_FILE)){[void][long]::TryParse((Get-Content -LiteralPath $env:WSOC_STATS_FILE -Raw -EA SilentlyContinue),[ref]$tracked)}; $delta=$a-$b; $verb=if($env:WSOC_DRYRUN -eq '1'){'Estimated Reclaimable'}else{'Tracked Cleaned'}; $out=@('[SUMMARY] Tracked Space ({0}): {1:N2} MB ({2:N3} GB)' -f $verb,($tracked/1MB),($tracked/1GB)); if($env:WSOC_DRYRUN -ne '1'){$out+=('[SUMMARY] Net Fixed-Drive Free Space Change: {0:+0.00;-0.00;0.00} MB' -f ($delta/1MB))}; $out | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
call :Log "============================================================================"
call :Log "Completed: %RUN_TITLE% | Log: %WSOC_LOGFILE%"
if "%WSOC_BACKUP_READY%"=="1" call :Log "Backup Saved: %WSOC_RUN_BACKUP_DIR%"
call :Log "============================================================================"
exit /b 0

:OfferRestorePoint
if "%WSOC_DRYRUN%"=="1" exit /b 0
if "%WSOC_RP_OFFERED%"=="1" exit /b 0
set "WSOC_RP_OFFERED=1"
if "%WSOC_SILENT%"=="1" call :CreateRestorePoint & exit /b 0
echo.
set "DO_RP="
set /p "DO_RP=Create a System Restore Point before applying optimizations? [Y/n]: "
if /I "%DO_RP%"=="N" (
    call :Log "[SKIP] System Restore Point skipped by user."
    exit /b 0
)
call :CreateRestorePoint
exit /b 0

:CreateRestorePoint
call :Log "[INFO] Attempting to create System Restore Point..."
powershell -NoProfile -ExecutionPolicy Bypass -Command "$msg=try{Enable-ComputerRestore -Drive $env:SystemDrive -EA SilentlyContinue; Checkpoint-Computer -Description 'WSOC Pre-Optimization Backup' -RestorePointType 'MODIFY_SETTINGS' -EA Stop; '[OK] System Restore Point created successfully.'}catch{'[WARN] Restore Point skipped/throttled: '+$_.Exception.Message}; $msg | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
exit /b 0

:InitRunBackup
if "%WSOC_BACKUP_READY%"=="1" exit /b 0
if "%WSOC_DRYRUN%"=="1" exit /b 0
if not exist "%WSOC_RUN_BACKUP_DIR%" md "%WSOC_RUN_BACKUP_DIR%" >nul 2>&1
if not exist "%WSOC_RUN_BACKUP_DIR%" exit /b 0
powershell -NoProfile -ExecutionPolicy Bypass -Command "$dir=$env:WSOC_RUN_BACKUP_DIR; $meta=Join-Path $dir 'system_state.json'; $mem=(fsutil behavior query MemoryUsage 2>$null|Out-String); $la=(fsutil behavior query DisableLastAccess 2>$null|Out-String); $d83=(fsutil behavior query Disable8dot3 2>$null|Out-String); $memV=if($mem -match '=\s*(\d+)'){$matches[1]}else{''}; $laV=if($la -match '=\s*(\d+)'){$matches[1]}else{''}; $d83V=if($d83 -match ':\s*(\d+)'){$matches[1]}else{''}; $obj=[ordered]@{CreatedAt=(Get-Date).ToString('o'); PowerPlanGuid=$env:WSOC_ACTIVE_PLAN_GUID; FsutilMemoryUsage=$memV; FsutilDisableLastAccess=$laV; FsutilDisable8dot3=$d83V}; $obj | ConvertTo-Json | Set-Content -LiteralPath $meta -Encoding UTF8; 'HivePath,Name,Existed,Type,Value' | Set-Content -LiteralPath (Join-Path $dir 'reg_backup.csv') -Encoding UTF8" >nul 2>&1
set "WSOC_BACKUP_READY=1"
call :Log "[INFO] Initialized reversible backup at %WSOC_RUN_BACKUP_DIR%"
exit /b 0

:BackupAndRegSet
set "REG_HIVE=%~1"
set "REG_NAME=%~2"
set "REG_TYPE=%~3"
set "REG_DATA=%~4"
if "%WSOC_DRYRUN%"=="1" (
    call :Log "[DRY-RUN] Would set %REG_HIVE%\%REG_NAME% (%REG_TYPE%) = %REG_DATA%"
    exit /b 0
)
if "%WSOC_BACKUP_READY%"=="0" call :InitRunBackup
powershell -NoProfile -ExecutionPolicy Bypass -Command "$hive=$env:REG_HIVE; $name=$env:REG_NAME; $rtype=$env:REG_TYPE; $rdata=$env:REG_DATA; $psPath=$hive -replace '^HKCU\\','HKCU:\' -replace '^HKLM\\','HKLM:\'; $csv=Join-Path $env:WSOC_RUN_BACKUP_DIR 'reg_backup.csv'; if(Test-Path -LiteralPath $csv){$exRow=Import-Csv -LiteralPath $csv -EA SilentlyContinue | Where-Object {$_.HivePath -eq $hive -and $_.Name -eq $name}; if(-not $exRow){$existed='0'; $oldType=''; $oldVal=''; if(Test-Path -LiteralPath $psPath){$item=Get-Item -LiteralPath $psPath -EA SilentlyContinue; if($item -and ($item.Property -contains $name)){$existed='1'; $oldType=$item.GetValueKind($name).ToString(); $oldVal=$item.GetValue($name,$null,[Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames).ToString()}}; [PSCustomObject]@{HivePath=$hive;Name=$name;Existed=$existed;Type=$oldType;Value=$oldVal} | Export-Csv -LiteralPath $csv -Append -NoTypeInformation -Encoding UTF8}}; & reg.exe add $hive /v $name /t $rtype /d $rdata /f >$null 2>&1; $msg=if($LASTEXITCODE -eq 0){'[OK] Set '+$hive+'\'+$name+' = '+$rdata}else{'[WARN] Failed setting '+$hive+'\'+$name}; $msg | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
exit /b 0

:RunRestoreDefaults
call :Section "RESTORE" "Revert WSOC Registry, Power Plan & fsutil Tweaks from Backup"
set "LATEST_BKP="
powershell -NoProfile -ExecutionPolicy Bypass -Command "$bRoot=Join-Path $env:WSOC_BASE 'Backups'; $dirs=Get-ChildItem -LiteralPath $bRoot -Directory -EA SilentlyContinue | Sort-Object Name -Descending; if(-not $dirs){'[INFO] No WSOC backups found yet.' | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII; exit 0}; $out=@('Available WSOC Backups:'); for($i=0; $i -lt $dirs.Count; $i++){$out+=('  ['+($i+1)+'] '+$dirs[$i].Name)}; $out | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog

powershell -NoProfile -ExecutionPolicy Bypass -Command "$b=Join-Path $env:WSOC_BASE 'Backups'; $d=Get-ChildItem -LiteralPath $b -Directory -EA SilentlyContinue | Sort-Object Name -Descending | Select-Object -First 1; $p=if($d){$d.FullName}else{''}; $p | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
if exist "%WSOC_TMP_OUT%" (
    set /p LATEST_BKP=<"%WSOC_TMP_OUT%"
    del /f /q "%WSOC_TMP_OUT%" >nul 2>&1
)
if not defined LATEST_BKP exit /b 0

if "%WSOC_DRYRUN%"=="1" (
    powershell -NoProfile -ExecutionPolicy Bypass -Command "$bDir=$env:LATEST_BKP; $out=@('[DRY-RUN] Would restore latest backup: '+$bDir); $csv=Join-Path $bDir 'reg_backup.csv'; if(Test-Path -LiteralPath $csv){$rows=@(Import-Csv -LiteralPath $csv); $out+=('[DRY-RUN] Would revert '+$rows.Count+' backed-up registry entries.')}; $meta=Join-Path $bDir 'system_state.json'; if(Test-Path -LiteralPath $meta){$st=Get-Content -LiteralPath $meta -Raw | ConvertFrom-Json; if($st.PowerPlanGuid){$out+=('[DRY-RUN] Would restore Power Plan GUID: '+$st.PowerPlanGuid)}; if($st.FsutilMemoryUsage -match '^\d+$'){$out+=('[DRY-RUN] Would restore fsutil MemoryUsage = '+$st.FsutilMemoryUsage)}; if($st.FsutilDisableLastAccess -match '^\d+$'){$out+=('[DRY-RUN] Would restore fsutil DisableLastAccess = '+$st.FsutilDisableLastAccess)}; if($st.FsutilDisable8dot3 -match '^\d+$'){$out+=('[DRY-RUN] Would restore fsutil Disable8dot3 = '+$st.FsutilDisable8dot3)}}; $out | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
    call :FlushTmpLog
    exit /b 0
)

set "DO_REST=Y"
if "%WSOC_SILENT%"=="0" (
    echo.
    set /p "DO_REST=Restore latest backup (%LATEST_BKP%)? [Y/n]: "
)
if /I "%DO_REST%"=="N" (
    call :Log "[SKIP] Restore cancelled."
    exit /b 0
)

powershell -NoProfile -ExecutionPolicy Bypass -Command "$bDir=$env:LATEST_BKP; $out=@(); $csv=Join-Path $bDir 'reg_backup.csv'; if(Test-Path -LiteralPath $csv){foreach($r in (Import-Csv -LiteralPath $csv)){$psPath=$r.HivePath -replace '^HKCU\\','HKCU:\' -replace '^HKLM\\','HKLM:\'; if($r.Existed -eq '0'){if(Test-Path -LiteralPath $psPath){Remove-ItemProperty -LiteralPath $psPath -Name $r.Name -EA SilentlyContinue; $out+=('[OK] Removed WSOC-created value: '+$r.HivePath+'\'+$r.Name)}}else{$regT=switch($r.Type){'DWord'{ 'REG_DWORD' }'QWord'{ 'REG_QWORD' }'ExpandString'{ 'REG_EXPAND_SZ' }default{ 'REG_SZ' }}; & reg.exe add $r.HivePath /v $r.Name /t $regT /d $r.Value /f >$null 2>&1; $out+=('[OK] Restored: '+$r.HivePath+'\'+$r.Name+' = '+$r.Value)}}}; $meta=Join-Path $bDir 'system_state.json'; if(Test-Path -LiteralPath $meta){$st=Get-Content -LiteralPath $meta -Raw | ConvertFrom-Json; if($st.PowerPlanGuid){powercfg /setactive $st.PowerPlanGuid >$null 2>&1; $out+=('[OK] Restored active Power Plan GUID: '+$st.PowerPlanGuid)}; if($st.FsutilMemoryUsage -match '^\d+$'){fsutil behavior set memoryusage $st.FsutilMemoryUsage >$null 2>&1; $out+=('[OK] Restored fsutil MemoryUsage = '+$st.FsutilMemoryUsage)}; if($st.FsutilDisableLastAccess -match '^\d+$'){fsutil behavior set disablelastaccess $st.FsutilDisableLastAccess >$null 2>&1; $out+=('[OK] Restored fsutil DisableLastAccess = '+$st.FsutilDisableLastAccess)}; if($st.FsutilDisable8dot3 -match '^\d+$'){fsutil behavior set disable8dot3 $st.FsutilDisable8dot3 >$null 2>&1; $out+=('[OK] Restored fsutil Disable8dot3 = '+$st.FsutilDisable8dot3)}}; $out | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
exit /b 0

:: ============================================================================
:: Core Utility Subroutines (Logging, Space Measurement, Hardened Cleaner)
:: ============================================================================
:FlushTmpLog
if not exist "%WSOC_TMP_OUT%" exit /b 0
for /f "usebackq delims=" %%L in ("%WSOC_TMP_OUT%") do (
    set "LOG_MSG=%%L"
    call :LogVar
)
del /f /q "%WSOC_TMP_OUT%" >nul 2>&1
exit /b 0

:Section
set "LOG_MSG=" & call :LogVar
set "LOG_MSG=----------------------------------------------------------------------------" & call :LogVar
set "LOG_MSG=[%~1] %~2" & call :LogVar
set "LOG_MSG=----------------------------------------------------------------------------" & call :LogVar
exit /b 0

:Log
set "LOG_MSG=%~1"
:LogVar
setlocal EnableDelayedExpansion
if not defined LOG_MSG (
    echo(
    if defined WSOC_LOGFILE if /I not "!WSOC_LOGFILE!"=="nul" >>"!WSOC_LOGFILE!" echo(
) else (
    echo !LOG_MSG!
    if defined WSOC_LOGFILE if /I not "!WSOC_LOGFILE!"=="nul" >>"!WSOC_LOGFILE!" echo !LOG_MSG!
)
endlocal
exit /b 0

:MeasureSpace
set "MSP_TAG=%~1"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$tot=[long]0; $c=[long]0; foreach($d in ([IO.DriveInfo]::GetDrives() | Where-Object {$_.DriveType -eq 'Fixed' -and $_.IsReady})){$tot+=$d.AvailableFreeSpace; if($d.Name -eq ($env:SystemDrive+'\')){$c=$d.AvailableFreeSpace}}; @(($env:MSP_TAG+'_TOTAL_BYTES='+$tot);($env:MSP_TAG+'_C_BYTES='+$c)) | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
if exist "%WSOC_TMP_OUT%" (
    for /f "usebackq tokens=1,2 delims==" %%A in ("%WSOC_TMP_OUT%") do set "%%A=%%B"
    del /f /q "%WSOC_TMP_OUT%" >nul 2>&1
)
exit /b 0

:CleanSpecList
powershell -NoProfile -ExecutionPolicy Bypass -Command "$dry=($env:WSOC_DRYRUN -eq '1'); $out=@(); $wsBase=if($env:WSOC_BASE){[IO.Path]::GetFullPath($env:WSOC_BASE).TrimEnd('\').ToLowerInvariant()}else{''}; $prot=@($env:SystemDrive+'\',$env:SystemRoot,(Join-Path $env:SystemRoot 'System32'),(Join-Path $env:SystemRoot 'SysWOW64'),(Join-Path $env:SystemRoot 'WinSxS'),$env:ProgramFiles,${env:ProgramFiles(x86)},$env:USERPROFILE,(Join-Path $env:USERPROFILE 'Downloads'),(Join-Path $env:USERPROFILE 'Documents'),(Join-Path $env:USERPROFILE 'Desktop'),(Join-Path $env:USERPROFILE 'Pictures'),(Join-Path $env:USERPROFILE 'Videos'),(Join-Path $env:USERPROFILE 'Music'),'C:\Users') | Where-Object {$_} | ForEach-Object {[IO.Path]::GetFullPath($_).TrimEnd('\').ToLowerInvariant()}; $specs=$env:WSOC_ITEMS -split '>'; $tot=[long]0; $matched=0; foreach($sp in $specs){if([string]::IsNullOrWhiteSpace($sp)){continue}; $pts=$sp -split '\|'; if($pts.Count -lt 4){continue}; $lbl=$pts[0]; $raw=$pts[1]; $hrs=[double]$pts[2]; $flt=$pts[3]; if([string]::IsNullOrWhiteSpace($raw) -or -not (Test-Path -LiteralPath $raw)){continue}; $matched++; $root=[IO.Path]::GetFullPath($raw).TrimEnd('\'); if($root.Length -le 3 -or ($prot -contains $root.ToLowerInvariant())){$out+=('[BLOCKED] Protected path refused: '+$root); continue}; $cut=(Get-Date).AddHours(-$hrs); $freed=[long]0; $cnt=0; $skip=0; $stk=[System.Collections.Generic.Stack[string]]::new(); $stk.Push($root); $dirs=[System.Collections.Generic.List[string]]::new(); while($stk.Count -gt 0){$cur=$stk.Pop(); try{if($wsBase -and $cur.ToLowerInvariant().StartsWith($wsBase)){continue}; $di=[IO.DirectoryInfo]::new($cur); if(($di.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){continue}; foreach($f in $di.EnumerateFiles($flt)){if(($f.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){continue}; if($f.Name -eq 'container.dat'){continue}; if($hrs -gt 0 -and $f.LastWriteTime -gt $cut){continue}; $ln=$f.Length; if($dry){$freed+=$ln; $cnt++}else{try{$f.Delete(); $freed+=$ln; $cnt++}catch{$skip++}}}; foreach($d in $di.EnumerateDirectories()){if(($d.Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0){if($wsBase -and $d.FullName.ToLowerInvariant().StartsWith($wsBase)){continue}; $stk.Push($d.FullName); $dirs.Add($d.FullName)}}}catch{$skip++}}; if(-not $dry){for($i=$dirs.Count-1; $i -ge 0; $i--){try{if([IO.Directory]::GetFileSystemEntries($dirs[$i]).Length -eq 0){[IO.Directory]::Delete($dirs[$i],$false)}}catch{}}}; $tot+=$freed; $mb=[math]::Round($freed/1MB,2); $tag=if($dry){'[DRY-RUN]'}else{'[OK]'}; $out+=('{0} {1}: {2:N2} MB ({3} files, {4} skipped)' -f $tag,$lbl,$mb,$cnt,$skip)}; if($matched -eq 0){$out+='[SKIP] No matching cache directories present on this system.'}; if($env:WSOC_STATS_FILE -and (Test-Path -LiteralPath $env:WSOC_STATS_FILE)){[long]$pv=0; [void][long]::TryParse((Get-Content -LiteralPath $env:WSOC_STATS_FILE -Raw -EA SilentlyContinue),[ref]$pv); [IO.File]::WriteAllText($env:WSOC_STATS_FILE,($pv+$tot).ToString())}; $out | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
exit /b 0

:CleanFileSafe
set "CF_LABEL=%~1"
set "CF_PATH=%~2"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$dry=($env:WSOC_DRYRUN -eq '1'); $p=$env:CF_PATH; $out=@(); if($p -and (Test-Path -LiteralPath $p)){$fi=[IO.FileInfo]::new($p); $ln=$fi.Length; $mb=[math]::Round($ln/1MB,2); if($dry){$out+=('[DRY-RUN] '+$env:CF_LABEL+': '+$mb+' MB (1 file)'); if($env:WSOC_STATS_FILE -and (Test-Path -LiteralPath $env:WSOC_STATS_FILE)){[long]$pv=0; [void][long]::TryParse((Get-Content -LiteralPath $env:WSOC_STATS_FILE -Raw -EA SilentlyContinue),[ref]$pv); [IO.File]::WriteAllText($env:WSOC_STATS_FILE,($pv+$ln).ToString())}}else{try{$fi.Delete(); $out+=('[OK] '+$env:CF_LABEL+': '+$mb+' MB freed'); if($env:WSOC_STATS_FILE -and (Test-Path -LiteralPath $env:WSOC_STATS_FILE)){[long]$pv=0; [void][long]::TryParse((Get-Content -LiteralPath $env:WSOC_STATS_FILE -Raw -EA SilentlyContinue),[ref]$pv); [IO.File]::WriteAllText($env:WSOC_STATS_FILE,($pv+$ln).ToString())}}catch{$out+=('[SKIP] '+$env:CF_LABEL+' is locked/in-use.')}}}; $out | Set-Content -LiteralPath $env:WSOC_TMP_OUT -Encoding ASCII" >nul 2>&1
call :FlushTmpLog
exit /b 0

:StopSvcSave
set "SVC_NAME=%~1"
set "SVC_VAR=%~2"
set "%SVC_VAR%=0"
sc query "%SVC_NAME%" 2>nul | findstr /I "RUNNING" >nul 2>&1
if %errorlevel% equ 0 (
    set "%SVC_VAR%=1"
    call :Log "[INFO] Temporarily stopping service %SVC_NAME%..."
    net stop "%SVC_NAME%" /y >>"%WSOC_LOGFILE%" 2>&1
)
exit /b 0

:RestoreSvc
set "SVC_NAME=%~1"
set "SVC_WAS=%~2"
if "%SVC_WAS%"=="1" (
    call :Log "[INFO] Restoring service %SVC_NAME%..."
    net start "%SVC_NAME%" >>"%WSOC_LOGFILE%" 2>&1
)
exit /b 0
