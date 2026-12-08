#!/usr/bin/env pwsh
#Requires -Version 7.0
<#
Ставит аннотированный тег релиза CreditInfo.AgentKit и отправляет его в origin.
Запускает человек после слияния изменений в main. Агент может запускать только
с -DryRun.

Использование: build/tag.ps1 [-DryRun]

Перед созданием тега скрипт проверяет версию, CHANGELOG, чистое рабочее дерево
и совпадение HEAD с origin/main. Push ветки main скрипт не выполняет.

Если локальный тег уже существует на HEAD, создание пропускается, а push
выполняется повторно. Это позволяет продолжить выпуск после сбоя первого push.
Существующий тег никогда не перемещается и не удаляется.
#>
[CmdletBinding()]
param(
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$scriptDir = Split-Path -Parent $PSCommandPath

function Fail([string]$Message) {
    [Console]::Error.WriteLine($Message)
    exit 1
}

# 1. Версия и имя тега вычисляются только валидатором.
$validateOutput = @(& (Join-Path $scriptDir 'validate.ps1'))
$validateExitCode = $LASTEXITCODE
if ($validateExitCode -ne 0) {
    exit $validateExitCode
}
$versionLine = $validateOutput | Where-Object { $_ -match '^Version=' } | Select-Object -First 1
$tagLine = $validateOutput | Where-Object { $_ -match '^Tag=' } | Select-Object -First 1
if (-not $versionLine -or -not $tagLine) {
    Fail 'validate.ps1 завершился успешно, но не вернул ожидаемые строки Version= и Tag=.'
}
$version = ($versionLine -split '=', 2)[1]
$tagName = ($tagLine -split '=', 2)[1]

$repoRootOutput = git -C (Split-Path -Parent $scriptDir) rev-parse --show-toplevel 2>$null
if ($LASTEXITCODE -ne 0 -or -not $repoRootOutput) {
    Fail 'Не удалось определить корень git-репозитория.'
}
$repoRoot = $repoRootOutput.Trim()

# 2. Реальный тег создаётся только из закоммиченного состояния.
$dirtyStatus = @(git -C $repoRoot status --porcelain)
if ($dirtyStatus.Count -gt 0) {
    if ($DryRun) {
        [Console]::Error.WriteLine("Предупреждение: рабочее дерево содержит изменения ($($dirtyStatus.Count)). Реальное создание тега будет отклонено.")
    }
    else {
        Fail 'Рабочее дерево не чистое. Закоммитьте изменения перед созданием тега.'
    }
}

# 3. Релизный коммит должен уже находиться в удалённой основной ветке.
$currentBranch = git -C $repoRoot symbolic-ref --quiet --short HEAD 2>$null
if ($LASTEXITCODE -ne 0 -or -not $currentBranch) {
    Fail 'HEAD не находится на локальной ветке. Перейдите на main перед созданием тега.'
}
if ($currentBranch.Trim() -ne 'main') {
    Fail "Текущая ветка - '$currentBranch'. Тег релиза создаётся только из main."
}

$headCommitOutput = git -C $repoRoot rev-parse HEAD 2>$null
$originMainCommitOutput = git -C $repoRoot rev-parse --verify origin/main 2>$null
if ($LASTEXITCODE -ne 0 -or -not $originMainCommitOutput) {
    Fail 'Не удалось определить origin/main. Настройте upstream и получите состояние удалённой ветки.'
}
$headCommit = $headCommitOutput.Trim()
$originMainCommit = $originMainCommitOutput.Trim()
if ($headCommit -ne $originMainCommit) {
    Fail "HEAD ($headCommit) не совпадает с origin/main ($originMainCommit). Отправьте или обновите main перед созданием тега. Скрипт push ветки не выполняет."
}

# 4. Существующий тег можно использовать повторно только на том же коммите.
$existingCommitOutput = git -C $repoRoot rev-parse -q --verify "$tagName^{commit}" 2>$null
$tagExists = $LASTEXITCODE -eq 0 -and $existingCommitOutput
if ($tagExists) {
    $existingCommit = $existingCommitOutput.Trim()
    if ($existingCommit -ne $headCommit) {
        Fail "Тег '$tagName' уже существует и указывает на $existingCommit, а не на текущий HEAD $headCommit."
    }
}

# 5. Сообщение аннотированного тега повторяет секцию текущей версии.
$changelogPath = Join-Path $repoRoot 'CHANGELOG.md'
$changelogLines = @(Get-Content -LiteralPath $changelogPath -Encoding utf8)
$headerPattern = "^## $([regex]::Escape($version))\s*$"
$headerIndex = -1
for ($i = 0; $i -lt $changelogLines.Count; $i++) {
    if ($changelogLines[$i] -match $headerPattern) {
        $headerIndex = $i
        break
    }
}
if ($headerIndex -lt 0) {
    Fail "${changelogPath}: секция версии $version не найдена после успешной валидации."
}
$bodyLines = @()
for ($i = $headerIndex + 1; $i -lt $changelogLines.Count; $i++) {
    if ($changelogLines[$i] -match '^## ') {
        break
    }
    $bodyLines += $changelogLines[$i]
}
$tagMessage = ($bodyLines -join "`n").Trim()
if (-not $tagMessage) {
    Fail "${changelogPath}: секция версии $version пуста после успешной валидации."
}

if ($DryRun) {
    if ($tagExists) {
        Write-Output "[DryRun] Тег '$tagName' уже существует на HEAD, создание пропускается."
    }
    else {
        Write-Output "[DryRun] git tag -a '$tagName' -m <секция CHANGELOG версии $version> --cleanup=verbatim"
    }
    Write-Output "[DryRun] git push origin '$tagName'"
    exit 0
}

# --cleanup=verbatim сохраняет Markdown-заголовки и другие строки сообщения без изменений.
if (-not $tagExists) {
    git -C $repoRoot tag -a $tagName -m $tagMessage --cleanup=verbatim
    if ($LASTEXITCODE -ne 0) {
        Fail 'git tag завершился с ошибкой.'
    }
    Write-Output "Тег '$tagName' создан на коммите $headCommit."
}
else {
    Write-Output "Тег '$tagName' уже существует на коммите $headCommit, повторное создание не требуется."
}

git -C $repoRoot push origin $tagName
if ($LASTEXITCODE -ne 0) {
    Fail "Тег '$tagName' существует локально, но git push завершился с ошибкой. После устранения причины повторите build/tag.ps1."
}
Write-Output "Тег '$tagName' отправлен в origin."
exit 0
