#!/usr/bin/env pwsh
#Requires -Version 7.0
<#
Проверяет, собирает и публикует пакет CreditInfo.AgentKit в NuGet-фиды
InternalNuget (GitLab Package Registry) и LocalNuget (локальный файловый фид
разработчика). Запускается вручную человеком; агент запускает только с -DryRun.

Использование: build/publish.ps1 [-DryRun]

Шаги:
  1. версия берётся из CI_COMMIT_TAG или единственного релизного тега на HEAD;
  2. validate.ps1 сверяет тег, Version в проекте и секцию CHANGELOG;
  3. рабочее дерево чистое (в -DryRun - предупреждение вместо ошибки);
  4. dotnet test -c Release;
  5. dotnet pack в artifacts/<версия>/, проверка состава пакета и .nuspec;
  6. dotnet nuget push в оба фида.

-DryRun выполняет шаги 1-5 и вместо шага 6 печатает команды push. Push в фиды
независим: недоступность одного не прерывает второй. Повторный запуск после
частичного сбоя безопасен: --skip-duplicate пропускает уже опубликованные
версии. NUGET_API_KEY необязателен: для InternalNuget учётные данные берутся
из NuGet.Config пользователя.
#>
[CmdletBinding()]
param(
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$scriptDir = Split-Path -Parent $PSCommandPath
$repoRootCandidate = Split-Path -Parent $scriptDir
$packageId = 'CreditInfo.AgentKit'
$targets = @('InternalNuget', 'LocalNuget')
$releaseTagPattern = '^\d+\.\d+\.\d+$'

function Fail([string]$Message) {
    [Console]::Error.WriteLine($Message)
    exit 1
}

$repoRootOutput = git -C $repoRootCandidate rev-parse --show-toplevel 2>$null
if ($LASTEXITCODE -ne 0 -or -not $repoRootOutput) {
    Fail 'Не удалось определить корень git-репозитория.'
}
$repoRoot = $repoRootOutput.Trim()
$projectDir = Join-Path $repoRoot 'src/CreditInfo.AgentKit'

# 1. Публикация привязана к тегу, а не только к версии в рабочих файлах.
$version = $env:CI_COMMIT_TAG
if ($version) {
    if ($version -notmatch $releaseTagPattern) {
        Fail "CI_COMMIT_TAG='$version' не является релизным тегом формата X.Y.Z."
    }
}
else {
    $tagsOnHead = @(git -C $repoRoot tag --points-at HEAD | Where-Object { $_ -match $releaseTagPattern })
    if ($tagsOnHead.Count -eq 0) {
        Fail 'HEAD не помечен релизным тегом, а CI_COMMIT_TAG не задан. Сначала выполните build/tag.ps1.'
    }
    if ($tagsOnHead.Count -gt 1) {
        Fail "На HEAD несколько релизных тегов: $($tagsOnHead -join ', ')."
    }
    $version = $tagsOnHead[0]
}

# 2. Единая валидация не даёт разойтись тегу, проекту и CHANGELOG.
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
$projectVersion = ($versionLine -split '=', 2)[1]
$validatedTag = ($tagLine -split '=', 2)[1]
if ($version -ne $projectVersion -or $version -ne $validatedTag) {
    Fail "Версия публикации '$version' не совпадает с версией проекта '$projectVersion' и тегом '$validatedTag'."
}

# 3. Реальный пакет должен собираться из закоммиченного состояния.
$dirty = @(git -C $repoRoot status --porcelain)
if ($dirty.Count -gt 0) {
    if ($DryRun) {
        [Console]::Error.WriteLine("Предупреждение: в рабочем дереве есть незакоммиченные изменения ($($dirty.Count)). Реальная публикация с ними будет отклонена.")
    }
    else {
        Fail 'В рабочем дереве есть незакоммиченные изменения. Закоммитьте их и повторите.'
    }
}

# 4. Проверка кода и содержимого набора.
& dotnet test (Join-Path $repoRoot 'CreditInfo.AgentKit.slnx') -c Release
if ($LASTEXITCODE -ne 0) {
    Fail 'dotnet test завершился с ошибкой.'
}

# 5. Паковка. Каталог очищается, чтобы не подхватить пакеты прошлых прогонов.
$artifactsDir = Join-Path $repoRoot "artifacts/$version"
if (Test-Path -LiteralPath $artifactsDir) {
    Remove-Item -Recurse -Force $artifactsDir
}
New-Item -ItemType Directory -Force -Path $artifactsDir | Out-Null

& dotnet pack $projectDir -c Release -o $artifactsDir
if ($LASTEXITCODE -ne 0) {
    Fail 'dotnet pack завершился с ошибкой.'
}

$expectedNupkgName = "$packageId.$version.nupkg"
$nupkgFiles = @(Get-ChildItem -Path $artifactsDir -Filter '*.nupkg' -File)
if ($nupkgFiles.Count -ne 1 -or $nupkgFiles[0].Name -ne $expectedNupkgName) {
    $actualNames = @($nupkgFiles | ForEach-Object { $_.Name })
    Fail "Ожидался ровно один пакет '$expectedNupkgName', найдено: $($actualNames -join ', ')."
}
$nupkgPath = $nupkgFiles[0].FullName

$extractDir = Join-Path ([System.IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
try {
    Expand-Archive -LiteralPath $nupkgPath -DestinationPath $extractDir
    $nuspecFiles = @(Get-ChildItem -Path $extractDir -Filter '*.nuspec' -File)
    if ($nuspecFiles.Count -ne 1) {
        Fail "В $nupkgPath ожидался ровно один .nuspec, найдено $($nuspecFiles.Count)."
    }
    $nuspecVersion = [regex]::Match(
        (Get-Content -LiteralPath $nuspecFiles[0].FullName -Raw -Encoding utf8),
        '<version>(?<version>[^<]+)</version>').Groups['version'].Value
    if ($nuspecVersion -ne $version) {
        Fail "Версия в .nuspec ($nuspecVersion) не равна релизному тегу ($version)."
    }
}
finally {
    Remove-Item -Recurse -Force $extractDir -ErrorAction SilentlyContinue
}

Write-Output "Пакет $packageId $version собран: $nupkgPath"

# 6. Фиды заданы в пользовательском NuGet.Config. Репозиторный nuget.config
#    очищает список источников, поэтому push выполняется из домашней папки.
$apiKey = $env:NUGET_API_KEY

if ($DryRun) {
    foreach ($source in $targets) {
        $keyPart = if ($apiKey) { ' --api-key <NUGET_API_KEY>' } else { '' }
        Write-Output "[DryRun] dotnet nuget push '$nupkgPath' --source $source$keyPart --skip-duplicate"
    }
    exit 0
}

$results = @()
Push-Location $HOME
try {
    foreach ($source in $targets) {
        if ($apiKey) {
            & dotnet nuget push $nupkgPath --source $source --api-key $apiKey --skip-duplicate
        }
        else {
            & dotnet nuget push $nupkgPath --source $source --skip-duplicate
        }

        if ($LASTEXITCODE -eq 0) {
            $results += [PSCustomObject]@{ Source = $source; Status = 'OK' }
        }
        else {
            [Console]::Error.WriteLine("${source}: push завершился с ошибкой (код $LASTEXITCODE): фид недоступен, пакет отклонён или не настроена аутентификация.")
            $results += [PSCustomObject]@{ Source = $source; Status = "Ошибка (код $LASTEXITCODE)" }
        }
    }
}
finally {
    Pop-Location
}

Write-Output ''
Write-Output "Итог публикации $packageId ${version}:"
foreach ($result in $results) {
    Write-Output "  $($result.Source): $($result.Status)"
}

if ($results | Where-Object { $_.Status -like 'Ошибка*' }) {
    exit 1
}
exit 0
