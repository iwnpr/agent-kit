#!/usr/bin/env pwsh
#Requires -Version 7.0
<#
Копирует агентные версии статей из закреплённого тега creditinfo-articles
в content/base/.agents/articles/ и записывает результат в articles.lock.json.

Файлы берутся из тега (git archive), а не из рабочего дерева клона, и
копируются байт в байт. Переносятся все статьи, у которых в теге есть папка
articles/<статья>/agent/ с файлами. Статьи, которых в теге нет, удаляются из
content/base/.agents/articles/; за пределами этой папки скрипт ничего не трогает.

Повторный запуск с тем же тегом не меняет ни одного файла.

Использование: build/sync-articles.ps1 -Tag <тег> [-Source <путь к клону>]
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Tag,

    # Локальный клон creditinfo-articles; по умолчанию - соседний с набором каталог.
    [string]$Source
)

$ErrorActionPreference = 'Stop'

function Fail([string]$Message) {
    [Console]::Error.WriteLine($Message)
    exit 1
}

$kitRoot = Split-Path -Parent (Split-Path -Parent $PSCommandPath)
if (-not $Source) {
    $Source = Join-Path (Split-Path -Parent $kitRoot) 'creditinfo-articles'
}
if (-not (Test-Path -LiteralPath $Source)) {
    Fail "Каталог со статьями не найден: $Source"
}

$kebabCase = '^[a-z0-9]+(-[a-z0-9]+)*$'
$destinationRoot = Join-Path $kitRoot 'content/base/.agents/articles'
$lockPath = Join-Path $kitRoot 'articles.lock.json'

# 1. Тег и его коммит.
$commit = (& git -C $Source rev-parse --verify --quiet "$Tag^{commit}")
if ($LASTEXITCODE -ne 0 -or -not $commit) {
    Fail "Тег '$Tag' не найден в $Source"
}

# 2. Содержимое тега распаковывается во временный каталог.
$workDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ("sync-articles-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $workDirectory | Out-Null

try {
    $archivePath = Join-Path $workDirectory 'articles.tar'
    $extractDirectory = Join-Path $workDirectory 'extracted'
    New-Item -ItemType Directory -Path $extractDirectory | Out-Null

    & git -C $Source archive --format=tar -o $archivePath $Tag articles
    if ($LASTEXITCODE -ne 0) { Fail "git archive завершился с кодом $LASTEXITCODE" }
    & tar -xf $archivePath -C $extractDirectory
    if ($LASTEXITCODE -ne 0) { Fail "tar завершился с кодом $LASTEXITCODE" }

    # 3. Список файлов для переноса: путь назначения -> путь источника.
    $plannedFiles = @{}
    $articleDirectories = Get-ChildItem -LiteralPath (Join-Path $extractDirectory 'articles') -Directory
    foreach ($articleDirectory in $articleDirectories) {
        $agentDirectory = Join-Path $articleDirectory.FullName 'agent'
        if (-not (Test-Path -LiteralPath $agentDirectory)) { continue }

        $entries = @(Get-ChildItem -LiteralPath $agentDirectory -Force)
        if ($entries.Count -eq 0) { continue }

        if ($articleDirectory.Name -notmatch $kebabCase) {
            Fail "Имя статьи не в kebab-case: $($articleDirectory.Name)"
        }
        foreach ($entry in $entries) {
            if ($entry.PSIsContainer -or $entry.Extension -ne '.md') {
                Fail "В agent/ статьи '$($articleDirectory.Name)' допустимы только файлы *.md: $($entry.Name)"
            }
            if ($entry.BaseName -notmatch $kebabCase) {
                Fail "Имя файла не в kebab-case: $($articleDirectory.Name)/$($entry.Name)"
            }
            $relativePath = "$($articleDirectory.Name)/$($entry.Name)"
            if ($plannedFiles.ContainsKey($relativePath)) {
                Fail "Два файла дают один путь назначения: $relativePath"
            }
            $plannedFiles[$relativePath] = $entry.FullName
        }
    }
    if ($plannedFiles.Count -eq 0) {
        Fail "В теге '$Tag' нет ни одной папки articles/*/agent/ с файлами"
    }

    # 4. Текущее состояние назначения: относительный путь -> sha256.
    $existingHashes = @{}
    if (Test-Path -LiteralPath $destinationRoot) {
        foreach ($file in Get-ChildItem -LiteralPath $destinationRoot -Recurse -File -Force) {
            $relativePath = [System.IO.Path]::GetRelativePath($destinationRoot, $file.FullName).Replace('\', '/')
            $existingHashes[$relativePath] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        }
    }

    # 5. Копирование: добавленные и изменённые файлы.
    $added = @()
    $changed = @()
    $lockFiles = @()
    foreach ($relativePath in ($plannedFiles.Keys | Sort-Object -Culture ([cultureinfo]::InvariantCulture))) {
        $sourceFile = $plannedFiles[$relativePath]
        $hash = (Get-FileHash -LiteralPath $sourceFile -Algorithm SHA256).Hash.ToLowerInvariant()

        if (-not $existingHashes.ContainsKey($relativePath)) {
            $added += $relativePath
        }
        elseif ($existingHashes[$relativePath] -ne $hash) {
            $changed += $relativePath
        }

        if ($existingHashes[$relativePath] -ne $hash) {
            $destinationFile = Join-Path $destinationRoot $relativePath
            New-Item -ItemType Directory -Path (Split-Path -Parent $destinationFile) -Force | Out-Null
            Copy-Item -LiteralPath $sourceFile -Destination $destinationFile -Force
        }

        $lockFiles += [ordered]@{
            path   = "content/base/.agents/articles/$relativePath"
            sha256 = $hash
        }
    }

    # 6. Удаление файлов и пустых папок статей, которых в теге нет.
    $removed = @($existingHashes.Keys | Where-Object { -not $plannedFiles.ContainsKey($_) } | Sort-Object)
    foreach ($relativePath in $removed) {
        Remove-Item -LiteralPath (Join-Path $destinationRoot $relativePath)
    }
    if (Test-Path -LiteralPath $destinationRoot) {
        $emptyDirectories = Get-ChildItem -LiteralPath $destinationRoot -Directory -Recurse -Force |
            Sort-Object { $_.FullName.Length } -Descending
        foreach ($directory in $emptyDirectories) {
            if (-not (Get-ChildItem -LiteralPath $directory.FullName -Force)) {
                Remove-Item -LiteralPath $directory.FullName
            }
        }
    }

    # 7. articles.lock.json: LF и перевод строки в конце, чтобы повторный запуск не давал диффа.
    $lock = [ordered]@{
        source = 'creditinfo-articles'
        tag    = $Tag
        commit = $commit
        files  = $lockFiles
    }
    $lockJson = ($lock | ConvertTo-Json -Depth 5).Replace("`r`n", "`n") + "`n"
    [System.IO.File]::WriteAllText($lockPath, $lockJson, [System.Text.UTF8Encoding]::new($false))

    $articleCount = @($plannedFiles.Keys | ForEach-Object { $_.Split('/')[0] } | Select-Object -Unique).Count
    Write-Host "Тег:     $Tag"
    Write-Host "Коммит:  $commit"
    Write-Host "Статей:  $articleCount, файлов: $($plannedFiles.Count)"
    Write-Host "Добавлено: $($added.Count), изменено: $($changed.Count), удалено: $($removed.Count)"
}
finally {
    Remove-Item -LiteralPath $workDirectory -Recurse -Force -ErrorAction SilentlyContinue
}
