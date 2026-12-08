#!/usr/bin/env pwsh
#Requires -Version 7.0
<#
Собирает AGENTS.md проекта: управляемый блок между маркерами agent-kit
(правила из content/agents-md/managed.md)
плюс проектная часть.

Таблица .agents/routing.md строится из поля when в шапках файлов <Target>/.agents/, то есть
отражает то, что реально лежит в проекте, а не в наборе. Порядок строк:
articles/<статья>/*.md, rules/*.md, skills/<навык>/SKILL.md; сортировка ординальная.

AGENTS.md ещё нет - создаётся: блок, пустая строка, content/agents-md/project.md.
AGENTS.md есть - заменяется только текст от строки <!-- agent-kit:begin ... -->
до строки <!-- agent-kit:end -->, остальное остаётся байт в байт. Если маркеров
нет, их несколько или конец стоит раньше начала, файл не меняется, скрипт
завершается с ошибкой. Повторный запуск без изменений входных данных не меняет файл.

Файл пишется в UTF-8 без BOM, с окончаниями строк LF. Если блок длиннее
120 строк, в stderr выводится предупреждение.

Использование: build/render-agents-md.ps1 -Target <корень проекта> [-Version <версия набора>]
#>
[CmdletBinding()]
param(
    # Корень проекта; в нём уже должна лежать папка .agents/.
    [Parameter(Mandatory)]
    [string]$Target,

    # Версия набора для открывающего маркера.
    [string]$Version = '0.0.0-dev'
)

$ErrorActionPreference = 'Stop'

$beginMarkerPrefix = '<!-- agent-kit:begin'
$endMarker = '<!-- agent-kit:end -->'
$maxBlockLines = 120

function Fail([string]$Message) {
    [Console]::Error.WriteLine($Message)
    exit 1
}

function Read-LfText([string]$Path) {
    return [System.IO.File]::ReadAllText($Path, [System.Text.UTF8Encoding]::new($false)).Replace("`r`n", "`n")
}

# Возвращает значение when из шапки файла или $null, если шапки или when нет.
# Многострочное значение даёт строку 'MULTILINE'.
function Get-WhenValue([string]$Path) {
    $lines = (Read-LfText $Path).Split("`n")
    if ($lines.Count -lt 2 -or $lines[0] -ne '---') { return $null }

    $endIndex = -1
    for ($i = 1; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -eq '---') { $endIndex = $i; break }
    }
    if ($endIndex -lt 0) { return $null }

    for ($i = 1; $i -lt $endIndex; $i++) {
        if ($lines[$i] -notmatch '^when:(.*)$') { continue }

        $value = $Matches[1].Trim()
        $nextLine = if ($i + 1 -lt $endIndex) { $lines[$i + 1] } else { '' }
        # Продолжение значения: следующая строка с отступом или пустое значение (блочная запись).
        if ($value -eq '' -or $value -match '^[|>]' -or $nextLine -match '^\s+\S') { return 'MULTILINE' }

        if ($value.Length -ge 2 -and (($value[0] -eq '"' -and $value[-1] -eq '"') -or ($value[0] -eq "'" -and $value[-1] -eq "'"))) {
            $value = $value.Substring(1, $value.Length - 2)
        }
        return $value
    }
    return $null
}

$kitRoot = Split-Path -Parent (Split-Path -Parent $PSCommandPath)
$managedPath = Join-Path $kitRoot 'content/agents-md/managed.md'
$projectPath = Join-Path $kitRoot 'content/agents-md/project.md'
$agentsDirectory = Join-Path $Target '.agents'
$agentsMdPath = Join-Path $Target 'AGENTS.md'

# 1. Проверка входных данных.
if (-not (Test-Path -LiteralPath $agentsDirectory -PathType Container)) {
    Fail "В проекте нет папки .agents/: $agentsDirectory"
}

# 2. Файлы для таблицы в порядке: статьи, правила, навыки.
$ordinal = [System.StringComparer]::Ordinal
$tableFiles = [System.Collections.Generic.List[string]]::new()

$articlesDirectory = Join-Path $agentsDirectory 'articles'
if (Test-Path -LiteralPath $articlesDirectory) {
    $articleNames = @(Get-ChildItem -LiteralPath $articlesDirectory -Directory | ForEach-Object Name)
    [Array]::Sort($articleNames, $ordinal)
    foreach ($articleName in $articleNames) {
        $fileNames = @(Get-ChildItem -LiteralPath (Join-Path $articlesDirectory $articleName) -File -Filter '*.md' | ForEach-Object Name)
        [Array]::Sort($fileNames, $ordinal)
        foreach ($fileName in $fileNames) { $tableFiles.Add("articles/$articleName/$fileName") }
    }
}

$rulesDirectory = Join-Path $agentsDirectory 'rules'
if (Test-Path -LiteralPath $rulesDirectory) {
    $fileNames = @(Get-ChildItem -LiteralPath $rulesDirectory -File -Filter '*.md' | ForEach-Object Name)
    [Array]::Sort($fileNames, $ordinal)
    foreach ($fileName in $fileNames) { $tableFiles.Add("rules/$fileName") }
}

$skillsDirectory = Join-Path $agentsDirectory 'skills'
if (Test-Path -LiteralPath $skillsDirectory) {
    $skillNames = @(Get-ChildItem -LiteralPath $skillsDirectory -Directory | ForEach-Object Name)
    [Array]::Sort($skillNames, $ordinal)
    foreach ($skillName in $skillNames) {
        if (Test-Path -LiteralPath (Join-Path $skillsDirectory "$skillName/SKILL.md") -PathType Leaf) {
            $tableFiles.Add("skills/$skillName/SKILL.md")
        }
    }
}

# 3. Поле when каждого файла; все файлы с проблемами перечисляются разом.
$tableRows = [System.Collections.Generic.List[string]]::new()
$problemFiles = [System.Collections.Generic.List[string]]::new()
foreach ($relativePath in $tableFiles) {
    $whenValue = Get-WhenValue (Join-Path $agentsDirectory $relativePath)
    if ($null -eq $whenValue) {
        $problemFiles.Add("${relativePath}: нет шапки или поля when")
        continue
    }
    if ($whenValue -ceq 'MULTILINE') {
        $problemFiles.Add("${relativePath}: поле when занимает несколько строк")
        continue
    }
    $tableRows.Add('| ' + $whenValue.Replace('|', '\|') + ' | `.agents/' + $relativePath + '` |')
}
if ($problemFiles.Count -gt 0) {
    Fail ("Не удалось получить when:`n" + ($problemFiles -join "`n"))
}

# 4. Блок правил и таблица для установленных файлов профиля.
$body = (Read-LfText $managedPath).TrimEnd("`n")
$block = "$beginMarkerPrefix $Version -->`n$body`n$endMarker"
$blockLines = $block.Split("`n")
$routing = (@('# Когда что читать', '', '| Когда | Файл |', '|---|---|') + $tableRows) -join "`n"

# 5. Запись в AGENTS.md.
if (-not (Test-Path -LiteralPath $agentsMdPath)) {
    $projectPart = (Read-LfText $projectPath).TrimEnd("`n")
    $content = $block + "`n`n" + $projectPart + "`n"
    $action = 'создан'
}
else {
    $existing = Read-LfText $agentsMdPath
    $beginMatches = [regex]::Matches($existing, '(?m)^' + [regex]::Escape($beginMarkerPrefix) + '.*$')
    $endMatches = [regex]::Matches($existing, '(?m)^' + [regex]::Escape($endMarker) + '$')
    if ($beginMatches.Count -ne 1 -or $endMatches.Count -ne 1) {
        Fail "В $agentsMdPath должно быть ровно по одному маркеру начала и конца, найдено: начал $($beginMatches.Count), концов $($endMatches.Count). Файл не изменён."
    }
    $beginIndex = $beginMatches[0].Index
    $endIndex = $endMatches[0].Index + $endMatches[0].Length
    if ($endMatches[0].Index -lt $beginIndex) {
        Fail "В $agentsMdPath маркер конца стоит раньше маркера начала. Файл не изменён."
    }
    $content = $existing.Substring(0, $beginIndex) + $block + $existing.Substring($endIndex)
    $action = 'обновлён'
}

[System.IO.File]::WriteAllText((Join-Path $agentsDirectory 'routing.md'), "$routing`n", [System.Text.UTF8Encoding]::new($false))
[System.IO.File]::WriteAllText($agentsMdPath, $content, [System.Text.UTF8Encoding]::new($false))

# 6. Итог.
if ($blockLines.Count -gt $maxBlockLines) {
    [Console]::Error.WriteLine("Предупреждение: управляемый блок занимает $($blockLines.Count) строк, бюджет - $maxBlockLines.")
}
Write-Host "Файл:           $agentsMdPath ($action)"
Write-Host "Строк таблицы:  $($tableRows.Count)"
Write-Host "Строк блока:    $($blockLines.Count)"
