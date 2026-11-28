# Донастройка проекта Unity/BunkerGame после создания в Unity Hub (Windows).
# Запуск из корня репозитория:  powershell -ExecutionPolicy Bypass -File Unity/Setup/setup.ps1
# Скрипт идемпотентный: существующие файлы и записи в manifest.json не трогает.
$ErrorActionPreference = 'Stop'
$setup    = $PSScriptRoot
$src      = Join-Path $setup 'Assets'
$project  = Join-Path (Split-Path $setup -Parent) 'BunkerGame'
$manifest = Join-Path $project 'Packages\manifest.json'
if (-not (Test-Path $manifest)) {
    throw "Нет $manifest. Сначала создайте проект в Unity Hub: New project -> Universal 3D -> имя BunkerGame, путь <репозиторий>\Unity"
}

# 1. Скрипты (Assets/Editor/Bunker, Assets/Scripts/Debug)
Get-ChildItem $src -Recurse -File | ForEach-Object {
    $rel = $_.FullName.Substring($src.Length + 1)
    $dst = Join-Path $project (Join-Path 'Assets' $rel)
    if (Test-Path $dst) { Write-Host "  есть  Assets\$rel" }
    else {
        New-Item -ItemType Directory -Force (Split-Path $dst) | Out-Null
        Copy-Item $_.FullName $dst
        Write-Host "  +     Assets\$rel"
    }
}

# 2. Пакеты: ядро, арт, Unity MCP
$deps = [ordered]@{
    'com.bunker.core'         = 'file:../../../Game/BunkerCore'
    'com.bunker.art'          = 'file:../../../Art'
    'com.coplaydev.unity-mcp' = 'https://github.com/CoplayDev/unity-mcp.git?path=/MCPForUnity#v10.3.0'
}
$text  = [IO.File]::ReadAllText($manifest)
$lines = @()
foreach ($k in $deps.Keys) {
    if ($text.Contains("`"$k`"")) { Write-Host "  есть  $k" }
    else { $lines += "    `"$k`": `"$($deps[$k])`","; Write-Host "  +     $k" }
}
if ($lines.Count -gt 0) {
    $i = $text.IndexOf('"dependencies"'); if ($i -lt 0) { throw 'В manifest.json нет "dependencies"' }
    $i = $text.IndexOf('{', $i) + 1
    $text = $text.Insert($i, "`n" + ($lines -join "`n"))
    [IO.File]::WriteAllText($manifest, $text, (New-Object Text.UTF8Encoding $false))
}
Write-Host "Готово. Вернитесь в Unity: он подтянет пакеты и скомпилирует скрипты."
