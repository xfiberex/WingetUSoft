<#
.SYNOPSIS
    Captura las capturas de pantalla del README conduciendo la app real por UI Automation.

.DESCRIPTION
    Lanza el WingetUSoft.exe ya compilado, fuerza tema e idioma, pulsa "Consultar actualizaciones",
    espera a que la tabla se llene y guarda un PNG por tema en docs/screenshots/.

    La app es unpackaged: su settings.json vive en %LocalAppData%\WingetUSoft, el mismo archivo que
    usa la instalación real del usuario. El script lo RESPALDA antes de tocarlo y lo RESTAURA siempre
    (incluso si falla), igual que hace SettingsBackup en los UI tests.

    Requiere sesión de escritorio interactiva y desatendida: la captura es una copia literal de lo que
    hay en pantalla (Graphics.CopyFromScreen sobre el rectángulo de la ventana), así que la ventana
    debe quedar en primer plano y sin nada encima. No requiere elevación (la app corre asInvoker).

.PARAMETER Exe
    Ruta al WingetUSoft.exe. Por defecto, el más reciente bajo src\WingetUSoft\bin\.

.PARAMETER Theme
    light, dark o both (por defecto).

.PARAMETER Language
    Idioma de la UI para las capturas: es, en, pt, fr, it. Por defecto es.

.PARAMETER SkipQuery
    No pulsa "Consultar actualizaciones" (captura la app en su estado vacío inicial).

.EXAMPLE
    .\tools\capture-screenshots.ps1
    .\tools\capture-screenshots.ps1 -Theme dark -Language en
#>
[CmdletBinding()]
param(
    [string]$Exe,
    [ValidateSet('light', 'dark', 'both')][string]$Theme = 'both',
    [ValidateSet('es', 'en', 'pt', 'fr', 'it')][string]$Language = 'es',
    [string]$OutDir,
    [int]$Width = 1280,
    [int]$Height = 860,
    [int]$QueryTimeoutSec = 180,
    [switch]$SkipQuery
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $OutDir) { $OutDir = Join-Path $repoRoot 'docs\screenshots' }

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class Win32Capture
{
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int w, int h, bool repaint);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hWnd);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hWnd, int attr, out RECT value, int size);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
}
'@

# El proceso de PowerShell debe ser DPI-aware o las coordenadas de pantalla vendrían virtualizadas
# (en un monitor al 125/150 % la captura saldría desplazada y recortada).
[void][Win32Capture]::SetProcessDPIAware()

function Resolve-Exe {
    if ($Exe) {
        if (-not (Test-Path $Exe)) { throw "No existe el ejecutable: $Exe" }
        return (Resolve-Path $Exe).Path
    }
    $binRoot = Join-Path $repoRoot 'src\WingetUSoft\bin'
    if (-not (Test-Path $binRoot)) { throw "No hay build. Ejecuta primero: dotnet build WingetUSoft.slnx" }
    $candidate = Get-ChildItem -Path $binRoot -Filter 'WingetUSoft.exe' -Recurse -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $candidate) { throw "No se encontró WingetUSoft.exe bajo $binRoot. Ejecuta: dotnet build WingetUSoft.slnx" }
    return $candidate.FullName
}

function Get-SettingsPath {
    Join-Path $env:LOCALAPPDATA 'WingetUSoft\settings.json'
}

# Escribe un settings.json a medida para la captura: tema e idioma fijos, y LastVersionSeen igual a la
# versión del .exe para que NO salte el diálogo de Novedades por encima de la ventana que queremos.
function Set-CaptureSettings([string]$exePath, [int]$themeMode) {
    $settingsPath = Get-SettingsPath
    $dir = Split-Path -Parent $settingsPath
    if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }

    $version = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($exePath)
    $seen = "{0}.{1}.{2}" -f $version.FileMajorPart, $version.FileMinorPart, $version.FileBuildPart

    $settings = [ordered]@{
        SilentMode               = $true
        RunUpdatesAsAdministrator = $false
        AutoCheckIntervalMinutes = 0
        ThemeMode                = $themeMode
        LogToFile                = $false
        MinimizeToTray           = $false
        ShowNotifications        = $false
        Language                 = $Language
        LastVersionSeen          = $seen
    }
    $settings | ConvertTo-Json | Set-Content -Path $settingsPath -Encoding UTF8
}

function Find-MainWindow([int]$processId, [int]$timeoutSec = 40) {
    $deadline = (Get-Date).AddSeconds($timeoutSec)
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $processId)
    while ((Get-Date) -lt $deadline) {
        $w = $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $cond)
        if ($w -and $w.Current.BoundingRectangle.Width -gt 0) { return $w }
        Start-Sleep -Milliseconds 300
    }
    throw "La ventana principal no apareció en $timeoutSec s."
}

function Find-ByAutomationId($parent, [string]$automationId, [int]$timeoutSec = 20) {
    $deadline = (Get-Date).AddSeconds($timeoutSec)
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $automationId)
    while ((Get-Date) -lt $deadline) {
        $el = $parent.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
        if ($el) { return $el }
        Start-Sleep -Milliseconds 300
    }
    throw "No se encontró el control '$automationId'."
}

function Invoke-Element($element) {
    $pattern = $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
    $pattern.Invoke()
}

# Busca una ventana hija del proceso (Configuración, Buscar, Historial, Desinstalar...) por un
# AutomationId que sólo exista en ESA ventana. Excluye la principal por su hwnd para no devolverla.
function Find-ChildWindow([int]$processId, [string]$probeId, $excludeHwnd, [int]$timeoutSec = 15) {
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $pidCond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $processId)
    $probeCond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $probeId)
    $deadline = (Get-Date).AddSeconds($timeoutSec)
    while ((Get-Date) -lt $deadline) {
        foreach ($w in $root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond)) {
            if ([IntPtr]$w.Current.NativeWindowHandle -eq $excludeHwnd) { continue }
            if ($w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $probeCond)) { return $w }
        }
        Start-Sleep -Milliseconds 400
    }
    return $null
}

# Cierra una ventana vía WindowPattern (equivale a pulsar la X); tolera que ya no exista.
function Close-Window($window) {
    try { $window.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch {}
}

# Abre un ítem del menú Herramientas que lanza una ventana hija, la reubica/redimensiona y la captura.
# Si $probeItems se indica, espera a que su ListView (por $listId) tenga esas filas antes de capturar
# (p. ej. la lista de winget en Desinstalar, que tarda). Va en try/catch: un fallo de una ventana no
# debe tumbar la captura principal ya guardada.
function Capture-ChildWindow($mainWindow, [int]$processId, $mainHwnd, [string]$menuBtn, [string]$menuItem,
                             [string]$probeId, [int]$w, [int]$h, [string]$outName,
                             [string]$listId, [int]$listTimeoutSec) {
    try {
        Expand-Element (Find-ByAutomationId $mainWindow $menuBtn)
        Start-Sleep -Milliseconds 600
        Invoke-Element (Find-ByAutomationId $mainWindow $menuItem)

        $child = Find-ChildWindow $processId $probeId $mainHwnd 15
        if (-not $child) { Write-Warning "  No apareció la ventana '$outName'; se omite."; return }

        $cHwnd = [IntPtr]$child.Current.NativeWindowHandle
        [void][Win32Capture]::MoveWindow($cHwnd, 90, 30, $w, $h, $true)
        Start-Sleep -Milliseconds 700

        if ($listId) {
            $list = Find-ByAutomationId $child $listId
            $itemCond = New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::ListItem)
            $deadline = (Get-Date).AddSeconds($listTimeoutSec)
            while ((Get-Date) -lt $deadline) {
                if ($list.FindAll([System.Windows.Automation.TreeScope]::Descendants, $itemCond).Count -gt 0) { break }
                Start-Sleep -Milliseconds 500
            }
            Start-Sleep -Seconds 2
        }

        Save-WindowPng $cHwnd (Join-Path $OutDir $outName)
        Close-Window $child
        Start-Sleep -Seconds 1
    } catch {
        Write-Warning "  No se pudo capturar '$outName': $($_.Exception.Message)"
    }
}

# Abre un ContentDialog del menú Ayuda (Acerca de / Novedades / Licencia). El diálogo se dibuja DENTRO
# de la ventana principal (XamlRoot) con una capa de atenuación, así que se captura el rect de la
# ventana principal. Se espera a un elemento propio del diálogo y se cierra con Escape.
function Capture-Dialog($mainWindow, $mainHwnd, [string]$menuItem, [string]$probeId, [string]$outName) {
    try {
        Expand-Element (Find-ByAutomationId $mainWindow 'btnAyuda')
        Start-Sleep -Milliseconds 600
        Invoke-Element (Find-ByAutomationId $mainWindow $menuItem)
        [void](Find-ByAutomationId $mainWindow $probeId 15)   # diálogo ya renderizado
        Start-Sleep -Milliseconds 900

        Save-WindowPng $mainHwnd (Join-Path $OutDir $outName)

        [void][Win32Capture]::SetForegroundWindow($mainHwnd)
        Start-Sleep -Milliseconds 200
        [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
        Start-Sleep -Milliseconds 700
    } catch {
        Write-Warning "  No se pudo capturar el diálogo '$outName': $($_.Exception.Message)"
    }
}

# Un DropDownButton (Herramientas/Ayuda) expone ExpandCollapse, no Invoke — igual que en MenuActions
# de los UI tests. Sus ítems de MenuFlyout cuelgan del árbol de la propia ventana (XamlRoot), así que
# se buscan como descendientes de $window, no del escritorio.
# Abre un menú: un DropDownButton expone ExpandCollapse; un Button con Flyout (Ayuda, en la barra de título
# desde la crítica de diseño de 2026-12-12) solo Invoke, y pulsarlo abre el menú igual.
function Expand-Element($element) {
    $pattern = $null
    if ($element.TryGetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern, [ref]$pattern)) {
        $pattern.Expand()
    } else {
        Invoke-Element $element
    }
}

# La consulta lanza winget y tarda; se espera a que el ListView tenga filas reales.
function Wait-ForPackages($window, [int]$timeoutSec) {
    $list = Find-ByAutomationId $window 'lvPackages'
    $deadline = (Get-Date).AddSeconds($timeoutSec)
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::ListItem)
    while ((Get-Date) -lt $deadline) {
        $items = $list.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
        if ($items.Count -gt 0) {
            Write-Host "  Tabla cargada: $($items.Count) paquetes." -ForegroundColor DarkGray
            Start-Sleep -Seconds 2   # deja que terminen las animaciones/relleno de la tabla
            return $items.Count
        }
        Start-Sleep -Milliseconds 500
    }
    Write-Warning "  La tabla sigue vacía tras $timeoutSec s (¿winget sin actualizaciones pendientes?). Se captura igual."
    return 0
}

function Save-WindowPng($hwnd, [string]$path) {
    [void][Win32Capture]::SetForegroundWindow($hwnd)
    Start-Sleep -Milliseconds 900   # deja que el DWM termine de repintar la ventana ya en primer plano

    $rect = New-Object Win32Capture+RECT
    $size = [System.Runtime.InteropServices.Marshal]::SizeOf($rect)
    # EXTENDED_FRAME_BOUNDS (no GetWindowRect): excluye el margen invisible de redimensionado del DWM,
    # que si no aparece como un borde transparente/negro alrededor de la captura.
    [void][Win32Capture]::DwmGetWindowAttribute($hwnd, [Win32Capture]::DWMWA_EXTENDED_FRAME_BOUNDS, [ref]$rect, $size)

    $w = $rect.Right - $rect.Left
    $h = $rect.Bottom - $rect.Top
    if ($w -le 0 -or $h -le 0) { throw "Rectángulo de ventana inválido ($w x $h)." }

    $bmp = New-Object System.Drawing.Bitmap $w, $h
    try {
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        try {
            $g.CopyFromScreen($rect.Left, $rect.Top, 0, 0, (New-Object System.Drawing.Size $w, $h))
        } finally { $g.Dispose() }
        $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    } finally { $bmp.Dispose() }

    Write-Host "  Guardada: $path ($w x $h)" -ForegroundColor Green
}

function Capture-Theme([string]$exePath, [string]$themeName) {
    $themeMode = if ($themeName -eq 'dark') { 2 } else { 1 }
    Write-Host "Capturando tema $themeName..." -ForegroundColor Cyan

    Set-CaptureSettings $exePath $themeMode

    $proc = Start-Process -FilePath $exePath -PassThru
    try {
        $window = Find-MainWindow $proc.Id
        $hwnd = [IntPtr]$window.Current.NativeWindowHandle

        # -Width y -Height son píxeles físicos: a otra escala la ventana mide menos DIP que los de diseño y la barra
        # de acciones salta de fila, algo que la app no hace a su tamaño real. Las capturas publicadas van al 100 %.
        # Se pregunta a la ventana: AppliedDPI, en el registro, no cambia hasta cerrar sesión.
        $windowDpi = [Win32Capture]::GetDpiForWindow($hwnd)
        if ($windowDpi -ne 96) {
            Write-Warning "La ventana está al $([math]::Round($windowDpi / 96 * 100)) %: las capturas no representarán el tamaño real de la app. Usa el 100 %."
        }

        [void][Win32Capture]::ShowWindow($hwnd, 9)      # SW_RESTORE
        [void][Win32Capture]::MoveWindow($hwnd, 60, 40, $Width, $Height, $true)
        Start-Sleep -Milliseconds 700

        if (-not $SkipQuery) {
            Write-Host "  Consultando actualizaciones (winget)..." -ForegroundColor DarkGray
            Invoke-Element (Find-ByAutomationId $window 'btnConsultar')
            [void](Wait-ForPackages $window $QueryTimeoutSec)
        }

        Save-WindowPng $hwnd (Join-Path $OutDir "main-$themeName.png")

        # Ventana "Buscar e instalar" (Tier E): con una búsqueda real hecha. Se captura en ambos temas.
        try {
            Expand-Element (Find-ByAutomationId $window 'btnHerramientas')
            Start-Sleep -Milliseconds 600
            Invoke-Element (Find-ByAutomationId $window 'menuBuscarInstalar')
            Start-Sleep -Seconds 2

            $root = [System.Windows.Automation.AutomationElement]::RootElement
            $pidCond = New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)

            $searchWindow = $null
            $deadline = (Get-Date).AddSeconds(15)
            while ((Get-Date) -lt $deadline -and -not $searchWindow) {
                foreach ($w in $root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond)) {
                    if ($w.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
                        (New-Object System.Windows.Automation.PropertyCondition(
                            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'btnBuscar')))) {
                        $searchWindow = $w; break
                    }
                }
                if (-not $searchWindow) { Start-Sleep -Milliseconds 400 }
            }

            if ($searchWindow) {
                $sHwnd = [IntPtr]$searchWindow.Current.NativeWindowHandle
                [void][Win32Capture]::MoveWindow($sHwnd, 90, 30, 1100, 760, $true)
                Start-Sleep -Milliseconds 600

                # Una búsqueda de verdad: una ventana vacía no enseña nada de la característica.
                $box = Find-ByAutomationId $searchWindow 'txtBuscar'
                $box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('7zip')
                Invoke-Element (Find-ByAutomationId $searchWindow 'btnBuscar')

                $list = Find-ByAutomationId $searchWindow 'lvResults'
                $itemCond = New-Object System.Windows.Automation.PropertyCondition(
                    [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                    [System.Windows.Automation.ControlType]::ListItem)
                $deadline = (Get-Date).AddSeconds(120)
                while ((Get-Date) -lt $deadline) {
                    if ($list.FindAll([System.Windows.Automation.TreeScope]::Descendants, $itemCond).Count -gt 0) { break }
                    Start-Sleep -Milliseconds 500
                }
                Start-Sleep -Seconds 2

                # Dos resultados marcados: así la captura enseña la instalación en lote («Instalar
                # seleccionados (2)»), no solo una lista. Solo casillas habilitadas: lo ya instalado no se marca.
                $checkCond = New-Object System.Windows.Automation.AndCondition(
                    (New-Object System.Windows.Automation.PropertyCondition(
                        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                        [System.Windows.Automation.ControlType]::CheckBox)),
                    (New-Object System.Windows.Automation.PropertyCondition(
                        [System.Windows.Automation.AutomationElement]::IsEnabledProperty, $true)))
                $marked = 0
                foreach ($check in $list.FindAll([System.Windows.Automation.TreeScope]::Descendants, $checkCond)) {
                    if ($marked -ge 2) { break }
                    $check.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
                    $marked++
                }
                Start-Sleep -Milliseconds 600

                Save-WindowPng $sHwnd (Join-Path $OutDir "search-$themeName.png")
                $searchWindow.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
                Start-Sleep -Seconds 1
            } else {
                Write-Warning "  No apareció la ventana de búsqueda; se omite esa captura."
            }
        } catch {
            Write-Warning "  No se pudo capturar la ventana de búsqueda: $($_.Exception.Message)"
        }

        # Ventana de Configuración (ambos temas). Va en try/catch aparte: si la navegación del menú
        # falla, la captura principal (ya guardada) no debe perderse por ello.
        try {
            Expand-Element (Find-ByAutomationId $window 'btnHerramientas')
            Start-Sleep -Milliseconds 600
            Invoke-Element (Find-ByAutomationId $window 'menuConfiguracion')
            Start-Sleep -Seconds 2

            $root = [System.Windows.Automation.AutomationElement]::RootElement
            $cond = New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)

            $settingsWindow = $null
            $deadline = (Get-Date).AddSeconds(15)
            while ((Get-Date) -lt $deadline -and -not $settingsWindow) {
                foreach ($w in $root.FindAll([System.Windows.Automation.TreeScope]::Children, $cond)) {
                    if ([IntPtr]$w.Current.NativeWindowHandle -ne $hwnd) { $settingsWindow = $w; break }
                }
                if (-not $settingsWindow) { Start-Sleep -Milliseconds 400 }
            }
            if ($settingsWindow) {
                # La ventana abre a su tamaño natural y las tarjetas quedan recortadas por el pie
                # (la página es desplazable). Se agranda antes de capturar para que se vean enteras.
                # Se agranda hasta casi el alto del área de trabajo (sin invadir la barra de tareas:
                # la captura es de pantalla, y la barra se dibujaría encima del pie de la ventana).
                $sHwnd = [IntPtr]$settingsWindow.Current.NativeWindowHandle
                $work = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
                [void][Win32Capture]::MoveWindow($sHwnd, 120, 4, 820, ($work.Height - 8), $true)
                Start-Sleep -Milliseconds 800
                Save-WindowPng $sHwnd (Join-Path $OutDir "settings-$themeName.png")
            } else {
                Write-Warning "  No apareció la ventana de Configuración; se omite esa captura."
            }
        } catch {
            Write-Warning "  No se pudo capturar la ventana de Configuración: $($_.Exception.Message)"
        }

        # Resto de superficies (ambos temas): diálogos de Ayuda (Acerca de / Novedades / Licencia) y
        # las ventanas Historial y Desinstalar. Van al final porque algunas dejan ventanas encima.
        # Configuración quedó abierta encima de la principal; ciérrala (y cualquier otra hija) para
        # no tapar el rect de la principal que capturan los diálogos.
        $root = [System.Windows.Automation.AutomationElement]::RootElement
        $pidCond = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
        foreach ($w in $root.FindAll([System.Windows.Automation.TreeScope]::Children, $pidCond)) {
            if ([IntPtr]$w.Current.NativeWindowHandle -ne $hwnd) { Close-Window $w }
        }
        Start-Sleep -Milliseconds 700

        # Reasegura tamaño/posición de la principal antes de capturar los diálogos que la usan de lienzo.
        [void][Win32Capture]::MoveWindow($hwnd, 60, 40, $Width, $Height, $true)
        Start-Sleep -Milliseconds 500

        Capture-Dialog $window $hwnd 'menuAcercaDe' 'VersionText' "about-$themeName.png"
        Capture-Dialog $window $hwnd 'menuWhatsNew' 'VersionText' "whatsnew-$themeName.png"
        Capture-Dialog $window $hwnd 'menuLicencia' 'BodyText'    "license-$themeName.png"

        # Ventanas hijas independientes. Desinstalar auto-carga la lista de winget (read-only) al abrir.
        Capture-ChildWindow $window $proc.Id $hwnd 'btnHerramientas' 'menuVerHistorial' 'lvHistory'   1180 720 "history-$themeName.png"   '' 0
        Capture-ChildWindow $window $proc.Id $hwnd 'btnHerramientas' 'menuDesinstalar'  'btnUninstall' 1180 760 "uninstall-$themeName.png" 'lvPackages' 120
    } finally {
        if (-not $proc.HasExited) {
            [void]$proc.CloseMainWindow()
            Start-Sleep -Seconds 2
            if (-not $proc.HasExited) { $proc.Kill() }
        }
    }
}

# ── Ejecución ───────────────────────────────────────────────────────────────────
$exePath = Resolve-Exe
if (-not (Test-Path $OutDir)) { New-Item -ItemType Directory -Path $OutDir -Force | Out-Null }

Write-Host "Ejecutable: $exePath" -ForegroundColor Gray
Write-Host "Salida:     $OutDir" -ForegroundColor Gray

# Respaldo del settings.json real del usuario (la app es unpackaged: es el mismo archivo).
$settingsPath = Get-SettingsPath
$backup = $null
if (Test-Path $settingsPath) {
    $backup = Join-Path $env:TEMP ("WingetUSoft.settings.capture.{0}.bak" -f (Get-Date -Format 'yyyyMMddHHmmss'))
    Copy-Item $settingsPath $backup -Force
    Write-Host "Respaldo de settings.json: $backup" -ForegroundColor Gray
}

try {
    $themes = if ($Theme -eq 'both') { @('light', 'dark') } else { @($Theme) }
    foreach ($t in $themes) { Capture-Theme $exePath $t }
    Write-Host "`nCapturas completadas en $OutDir" -ForegroundColor Green
} finally {
    if ($backup) {
        Copy-Item $backup $settingsPath -Force
        Remove-Item $backup -Force
        Write-Host "settings.json restaurado." -ForegroundColor Gray
    } elseif (Test-Path $settingsPath) {
        # No había settings previo: la app se estrenó con esta captura; no dejamos rastro.
        Remove-Item $settingsPath -Force
        Write-Host "settings.json de captura eliminado (no había uno previo)." -ForegroundColor Gray
    }
}
