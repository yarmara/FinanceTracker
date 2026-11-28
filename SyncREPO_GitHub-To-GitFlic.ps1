#requires -Version 5.1
<#
Finance Tracker: безопасная односторонняя синхронизация GitHub -> GitFlic.
Копирует новые и fast-forward-коммиты веток, а также новые теги.
Не удаляет ветки/теги GitFlic, не применяет --force, не меняет C:\FinanceTracker.
Пример: .\SyncREPO_GitHub-To-GitFlic.ps1 -DryRun
         .\SyncREPO_GitHub-To-GitFlic.ps1
#>
[CmdletBinding()]
param(
    [switch] $DryRun
)

$ErrorActionPreference = 'Stop'
$GitHubUrl = 'https://github.com/yarmara/FinanceTracker.git'
$GitFlicUrl = 'https://gitflic.ru/project/chuprynin/financetracker.git'
$workDir = Join-Path ([System.IO.Path]::GetTempPath()) ('FinanceTracker-git-sync-' + [guid]::NewGuid().ToString('N'))

function Get-GitFailureHint {
    param([string] $Output, [string] $Service)
    switch -Regex ($Output) {
        'Could not resolve host|Name or service not known|Could not resolve proxy|Temporary failure in name resolution' {
            return "Не определяется адрес $Service. Проверьте DNS, интернет и прокси."
        }
        'Failed to connect|Connection timed out|Connection refused|Network is unreachable|Could not connect|Operation timed out' {
            return "Нет соединения с $Service. Проверьте доступность HTTPS/443."
        }
        'SSL certificate problem|certificate verify failed|schannel.*certificate' {
            return "Ошибка проверки HTTPS-сертификата $Service. Проверьте сертификаты, прокси и дату Windows."
        }
        'Authentication failed|Invalid username or password|could not read Username|terminal prompts disabled|401 Unauthorized' {
            return "Не пройдена аутентификация $Service. Проверьте учётные данные Git Credential Manager или токен."
        }
        '403|Permission .* denied|Write access to repository not granted|not allowed to push' {
            return "Для $Service не хватает прав. Проверьте доступ на чтение и запись."
        }
        'Repository not found|repository .* not found|404 Not Found|The requested URL returned error: 404' {
            return "Репозиторий $Service не найден либо для текущего пользователя закрыт доступ."
        }
        'non-fast-forward|fetch first|stale info|rejected' {
            return "$Service отклонил отправку: удалённая история изменилась или для ссылки недостаточно прав."
        }
        default { return "Проверьте вывод Git на этапе $Service." }
    }
}

function Invoke-GitChecked {
    param(
        [Parameter(Mandatory = $true)][string[]] $GitArgs,
        [Parameter(Mandatory = $true)][string] $Step,
        [string] $Service = 'Git'
    )
    # В Windows PowerShell 5.1 полезный stderr Git не должен сам прерывать работу.
    $oldPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $lines = @(& git @GitArgs 2>&1)
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $oldPreference
    }
    $output = ($lines | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine
    if ($exitCode -ne 0) {
        $hint = Get-GitFailureHint -Output $output -Service $Service
        throw "Ошибка: $Step (код Git: $exitCode).`n$hint`n$output"
    }
    return $output
}

function Get-RefNames {
    param([string] $Repository, [string[]] $Namespaces)
    $arguments = @('-C', $Repository, 'for-each-ref', '--format=%(refname)') + $Namespaces
    $result = Invoke-GitChecked -GitArgs $arguments -Step 'чтение ссылок Git'
    return @($result -split '[\r\n]+' | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
}

function Test-Ancestor {
    param([string] $Repository, [string] $Older, [string] $Newer)
    $oldPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $null = & git -C $Repository merge-base --is-ancestor $Older $Newer 2>&1
        $code = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $oldPreference
    }
    if ($code -eq 0) { return $true }
    if ($code -eq 1) { return $false }
    throw "Не удалось проверить историю ветки (git merge-base, код $code)."
}

try {
    Write-Host '=== FinanceTracker: синхронизация GitHub -> GitFlic ===' -ForegroundColor Cyan
    if ($DryRun) { Write-Host 'РЕЖИМ ПРОВЕРКИ: фактической отправки не будет.' -ForegroundColor Yellow }
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
        throw 'Git for Windows не найден в PATH. Сначала установите Git.'
    }
    if ($GitHubUrl -eq $GitFlicUrl) { throw 'Адреса источника и получателя совпадают.' }

    Write-Host '[1/6] Проверяю доступность GitHub...' -ForegroundColor Cyan
    $null = Invoke-GitChecked -GitArgs @('-c', 'http.lowSpeedLimit=1', '-c', 'http.lowSpeedTime=30', 'ls-remote', $GitHubUrl, 'HEAD') -Step 'проверка источника' -Service 'GitHub'
    Write-Host '[2/6] Проверяю доступность GitFlic...' -ForegroundColor Cyan
    $null = Invoke-GitChecked -GitArgs @('-c', 'http.lowSpeedLimit=1', '-c', 'http.lowSpeedTime=30', 'ls-remote', $GitFlicUrl, 'HEAD') -Step 'проверка приёмника' -Service 'GitFlic'

    Write-Host '[3/6] Загружаю GitHub в отдельный временный bare-репозиторий...' -ForegroundColor Cyan
    $null = Invoke-GitChecked -GitArgs @('clone', '--bare', $GitHubUrl, $workDir) -Step 'клонирование GitHub' -Service 'GitHub'

    # Выборка GitFlic идёт в отдельные временные refs/gitflic/*,
    # чтобы не перезаписывать ссылки и теги GitHub.
    Write-Host '[4/6] Получаю сведения о ветках и тегах GitFlic...' -ForegroundColor Cyan
    $null = Invoke-GitChecked -GitArgs @('-C', $workDir, 'fetch', '--no-tags', $GitFlicUrl, '+refs/heads/*:refs/gitflic/heads/*', '+refs/tags/*:refs/gitflic/tags/*') -Step 'чтение веток и тегов GitFlic' -Service 'GitFlic'

    $githubRefs = @(Get-RefNames -Repository $workDir -Namespaces @('refs/heads', 'refs/tags'))
    $gitflicRefs = @(Get-RefNames -Repository $workDir -Namespaces @('refs/gitflic/heads', 'refs/gitflic/tags'))
    $targetSet = @{}
    foreach ($ref in $gitflicRefs) { $targetSet[$ref] = $true }
    if ($githubRefs.Count -eq 0) { throw 'У GitHub нет веток или тегов для синхронизации.' }

    $refSpecs = New-Object 'System.Collections.Generic.List[string]'
    $updates = New-Object 'System.Collections.Generic.List[string]'
    $problems = New-Object 'System.Collections.Generic.List[string]'

    foreach ($sourceRef in $githubRefs) {
        $isBranch = $sourceRef.StartsWith('refs/heads/')
        $remoteTrackingRef = if ($isBranch) {
            $sourceRef.Replace('refs/heads/', 'refs/gitflic/heads/')
        }
        else {
            $sourceRef.Replace('refs/tags/', 'refs/gitflic/tags/')
        }
        $sourceSha = (Invoke-GitChecked -GitArgs @('-C', $workDir, 'rev-parse', $sourceRef) -Step "чтение $sourceRef").Trim()
        if ($targetSet.ContainsKey($remoteTrackingRef)) {
            $remoteSha = (Invoke-GitChecked -GitArgs @('-C', $workDir, 'rev-parse', $remoteTrackingRef) -Step "чтение $remoteTrackingRef").Trim()
            if ($sourceSha -eq $remoteSha) { continue }
            if (-not $isBranch) {
                $problems.Add("Тег уже есть в GitFlic, но указывает на другой объект: $sourceRef")
                continue
            }
            if (-not (Test-Ancestor -Repository $workDir -Older $remoteTrackingRef -Newer $sourceRef)) {
                $problems.Add("Ветка GitFlic не является предком ветки GitHub: $sourceRef (истории разошлись)")
                continue
            }
            $updates.Add("Обновить ветку: $sourceRef")
        }
        else {
            $updates.Add("Добавить ссылку: $sourceRef")
        }
        $refSpecs.Add("${sourceRef}:${sourceRef}")
    }

    if ($problems.Count -gt 0) {
        Write-Host 'Найдены расхождения, которые нельзя исправлять автоматически:' -ForegroundColor Red
        foreach ($problem in $problems) { Write-Host "  - $problem" -ForegroundColor Red }
        throw 'Синхронизация остановлена без отправки. Не используйте --force вслепую: сначала согласуйте историю репозиториев.'
    }

    if ($refSpecs.Count -eq 0) {
        Write-Host 'GitFlic уже содержит все ветки и теги GitHub; отправлять нечего.' -ForegroundColor Green
        exit 0
    }
    Write-Host '[5/6] План синхронизации:' -ForegroundColor Cyan
    foreach ($item in $updates) { Write-Host "  - $item" }

    # Проверка Git-сервером перед реальной отправкой, без --force и без удаления.
    $pushArgs = @('-C', $workDir, 'push', '--porcelain', '--dry-run', $GitFlicUrl) + $refSpecs.ToArray()
    $dryOutput = Invoke-GitChecked -GitArgs $pushArgs -Step 'пробная отправка в GitFlic' -Service 'GitFlic'
    if (-not [string]::IsNullOrWhiteSpace($dryOutput)) { Write-Host $dryOutput }
    if ($DryRun) {
        Write-Host '[6/6] Пробный запуск завершён. В GitFlic ничего не менялось.' -ForegroundColor Green
    }
    else {
        Write-Host '[6/6] Отправляю ветки и теги в GitFlic (без --force)...' -ForegroundColor Cyan
        $realArgs = @('-C', $workDir, 'push', '--porcelain', $GitFlicUrl) + $refSpecs.ToArray()
        $realOutput = Invoke-GitChecked -GitArgs $realArgs -Step 'отправка в GitFlic' -Service 'GitFlic'
        if (-not [string]::IsNullOrWhiteSpace($realOutput)) { Write-Host $realOutput }
        Write-Host 'Синхронизация GitHub -> GitFlic завершена успешно.' -ForegroundColor Green
    }
}
catch {
    Write-Host ''
    Write-Host 'СИНХРОНИЗАЦИЯ НЕ ВЫПОЛНЕНА:' -ForegroundColor Red
    Write-Host $_.Exception.Message -ForegroundColor Red
    exit 1
}
finally {
    if (Test-Path -LiteralPath $workDir) {
        try { Remove-Item -LiteralPath $workDir -Recurse -Force -ErrorAction Stop }
        catch { Write-Warning "Не удалось удалить временный каталог $workDir`: $_" }
    }
}
