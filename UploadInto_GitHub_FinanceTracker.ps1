#requires -Version 5.1
<#
FinanceTracker: безопасная публикация исходников на GitHub и создание ZIP.
Windows PowerShell 5.1 / PowerShell 7.

- Рабочая папка: C:\FinanceTracker.
- Сохраняет существующую историю GitHub/main; никогда не использует --force.
- При первом запуске в папке без .git привязывает текущие файлы к истории
  GitHub с помощью fetch + reset --mixed (не перезаписывает исходники).
- Если локальная история отстаёт или разошлась с GitHub, останавливается.
- Если обнаружены удаляемые отслеживаемые файлы, останавливается. Для
  намеренных удалений можно запустить с -AllowDeletes после проверки списка.
- После успешной отправки архивирует только self-contained FinanceTracker.exe,
  без резервных копий базы и личных данных из каталога publish.
- GitFlic не изменяет: затем запустите SyncREPO_GitHub-To-GitFlic.ps1.
#>
[CmdletBinding()]
param(
    [switch] $AllowDeletes
)

$ErrorActionPreference = 'Stop'
$ProjectPath = 'C:\FinanceTracker'
$RepoUrl = 'https://github.com/yarmara/FinanceTracker.git'
$PublishPath = Join-Path $ProjectPath 'publish\win-x64'
$ExecutablePath = Join-Path $PublishPath 'FinanceTracker.exe'

function Get-GitFailureHint {
    param([string] $Output)
    switch -Regex ($Output) {
        'Could not resolve host|Could not resolve proxy|Name or service not known|Temporary failure in name resolution' {
            return 'Не определяется адрес GitHub. Проверьте интернет, DNS и прокси.'
        }
        'Failed to connect|Connection timed out|Connection refused|Could not connect|Network is unreachable|Operation timed out|Connection was reset' {
            return 'Нет соединения с GitHub. Проверьте доступность HTTPS/443.'
        }
        'SSL certificate problem|certificate verify failed|schannel.*certificate' {
            return 'Ошибка HTTPS-сертификата. Проверьте сертификаты, прокси и дату Windows.'
        }
        'Authentication failed|Invalid username or password|could not read Username|terminal prompts disabled|401 Unauthorized' {
            return 'Не прошла авторизация GitHub. Проверьте Git Credential Manager или токен.'
        }
        '403|Permission to .* denied|Write access to repository not granted|permission denied.*github' {
            return 'Нет прав записи в GitHub или доступ запрещён.'
        }
        'Repository not found|repository .* not found|404 Not Found|The requested URL returned error: 404' {
            return 'Репозиторий не найден либо недоступен текущей учётной записи.'
        }
        'Author identity unknown|unable to auto-detect email address|Please tell me who you are' {
            return 'Для коммита задайте git config user.name и git config user.email.'
        }
        'non-fast-forward|fetch first|stale info|rejected|failed to push some refs' {
            return 'GitHub не принял отправку: удалённая история изменилась или недостаточно прав. Скрипт не применяет --force.'
        }
        default { return 'Изучите подробный вывод Git ниже.' }
    }
}

function Invoke-GitRaw {
    param([Parameter(Mandatory = $true)][string[]] $GitArgs)
    # PowerShell 5.1 иногда преобразует stderr Git в ErrorRecord даже при
    # успешном коде возврата. Ориентируемся на фактический exit code.
    $oldPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $lines = @(& git @GitArgs 2>&1)
        $code = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $oldPreference
    }
    $output = ($lines | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine
    return [pscustomobject]@{ ExitCode = $code; Output = $output }
}

function Invoke-GitChecked {
    param(
        [Parameter(Mandatory = $true)][string[]] $GitArgs,
        [Parameter(Mandatory = $true)][string] $Step
    )
    $result = Invoke-GitRaw -GitArgs $GitArgs
    if ($result.ExitCode -ne 0) {
        $hint = Get-GitFailureHint -Output $result.Output
        throw "Сбой '$Step' (код Git: $($result.ExitCode)).`n$hint`n$($result.Output)"
    }
    return [string]$result.Output
}

function Test-GitAncestor {
    param([string] $Older, [string] $Newer)
    $result = Invoke-GitRaw -GitArgs @('-C', $ProjectPath, 'merge-base', '--is-ancestor', $Older, $Newer)
    if ($result.ExitCode -eq 0) { return $true }
    if ($result.ExitCode -eq 1) { return $false }
    throw "Не удалось сравнить истории коммитов (git merge-base, код $($result.ExitCode)).`n$($result.Output)"
}

try {
    Write-Host '=== FinanceTracker: безопасная публикация в GitHub ===' -ForegroundColor Cyan

    if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
        throw 'Git for Windows не найден в PATH.'
    }
    if (-not (Test-Path -LiteralPath $ProjectPath -PathType Container)) {
        throw "Папка проекта отсутствует: $ProjectPath"
    }
    if (-not (Test-Path -LiteralPath (Join-Path $ProjectPath 'FinanceTracker.csproj') -PathType Leaf)) {
        throw "Нет FinanceTracker.csproj непосредственно в $ProjectPath. Проверьте, нет ли лишней вложенной папки."
    }
    if (-not (Test-Path -LiteralPath (Join-Path $ProjectPath '.gitignore') -PathType Leaf)) {
        throw 'Нет .gitignore: перед отправкой настройте исключение bin/, obj/, publish/ и файлов базы данных.'
    }
    if (-not (Test-Path -LiteralPath $ExecutablePath -PathType Leaf)) {
        throw "Нет готового EXE: $ExecutablePath`nСначала выполните .\build-release.ps1 в $ProjectPath."
    }

    # Проверяем сервер и реальную ветку main до git init/reset/add/commit.
    Write-Host '[1/7] Проверка GitHub и ветки main...' -ForegroundColor Cyan
    $remoteOutput = Invoke-GitChecked -Step 'доступность GitHub' -GitArgs @(
        '-c', 'http.lowSpeedLimit=1', '-c', 'http.lowSpeedTime=30',
        'ls-remote', '--heads', $RepoUrl, 'refs/heads/main'
    )
    if ($remoteOutput -notmatch '(?m)^[0-9a-fA-F]{40,64}\s+refs/heads/main\s*$') {
        throw 'GitHub доступен, но ветка main не найдена. Автоматически создавать новую историю вместо существующей нельзя.'
    }
    Write-Host 'GitHub и ветка main доступны.' -ForegroundColor Green

    Write-Host '[2/7] Проверка локальной истории...' -ForegroundColor Cyan
    $gitMetadata = Join-Path $ProjectPath '.git'
    if (-not (Test-Path -LiteralPath $gitMetadata)) {
        # Инициализация не затрагивает файлы проекта. Не создаём локальный
        # независимый первый коммит, так как на GitHub история уже существует.
        $null = Invoke-GitChecked -Step 'git init' -GitArgs @('init', '-b', 'main', $ProjectPath)
        Write-Host 'Локальная .git отсутствовала: создана без независимого коммита.'
    }

    $root = (Invoke-GitChecked -Step 'определение корня Git' -GitArgs @('-C', $ProjectPath, 'rev-parse', '--show-toplevel')).Trim()
    $expectedRoot = [IO.Path]::GetFullPath($ProjectPath).TrimEnd('\', '/')
    $actualRoot = [IO.Path]::GetFullPath($root).TrimEnd('\', '/')
    if ($actualRoot -ne $expectedRoot) {
        throw "Каталог относится к другому Git-репозиторию: $actualRoot. Выполнение остановлено."
    }

    $branchResult = Invoke-GitRaw -GitArgs @('-C', $ProjectPath, 'symbolic-ref', '--quiet', '--short', 'HEAD')
    if ($branchResult.ExitCode -ne 0 -or $branchResult.Output.Trim() -ne 'main') {
        throw "Текущая ветка не main (или HEAD отделён): '$($branchResult.Output.Trim())'. Скрипт не переключает ветки автоматически."
    }

    $remotes = Invoke-GitChecked -Step 'список remote' -GitArgs @('-C', $ProjectPath, 'remote')
    if ((@($remotes -split '[\r\n]+' | Where-Object { $_ -eq 'origin' })).Count -eq 0) {
        $null = Invoke-GitChecked -Step 'добавление origin' -GitArgs @('-C', $ProjectPath, 'remote', 'add', 'origin', $RepoUrl)
        Write-Host 'Добавлен origin -> GitHub.'
    }
    else {
        $currentOrigin = (Invoke-GitChecked -Step 'проверка origin' -GitArgs @('-C', $ProjectPath, 'remote', 'get-url', 'origin')).Trim()
        if ($currentOrigin -ne $RepoUrl) {
            throw "Origin указывает на другой адрес: $currentOrigin`nОжидается: $RepoUrl`nИсправьте адрес вручную, чтобы случайно не затронуть другой репозиторий."
        }
    }

    Write-Host '[3/7] Получение актуальной истории GitHub...' -ForegroundColor Cyan
    $null = Invoke-GitChecked -Step 'git fetch origin main' -GitArgs @('-C', $ProjectPath, 'fetch', '--no-tags', 'origin', 'main')
    $remoteCommit = (Invoke-GitChecked -Step 'чтение origin/main' -GitArgs @('-C', $ProjectPath, 'rev-parse', '--verify', 'refs/remotes/origin/main')).Trim()
    $localHeadResult = Invoke-GitRaw -GitArgs @('-C', $ProjectPath, 'rev-parse', '--verify', 'HEAD')

    if ($localHeadResult.ExitCode -ne 0) {
        # reset --mixed подключает указатель main к существующей истории и
        # выравнивает индекс, НЕ изменяя ни один рабочий файл.
        Write-Host 'Первое подключение к истории GitHub; рабочие исходники останутся на месте.' -ForegroundColor Yellow
        $null = Invoke-GitChecked -Step 'привязка истории к origin/main' -GitArgs @('-C', $ProjectPath, 'reset', '--mixed', 'origin/main')
    }
    elseif (-not (Test-GitAncestor -Older $remoteCommit -Newer 'HEAD')) {
        if (Test-GitAncestor -Older 'HEAD' -Newer $remoteCommit) {
            throw @'
Удалённая ветка GitHub/main содержит новые коммиты, которых нет локально.
Исходники НЕ отправлены. Сохраните локальные изменения, затем обновите
ветку main из origin/main безопасным слиянием или ребейзом.
Не используйте --force.
'@
        }
        throw @'
Локальная и удалённая ветки main имеют несовместимую историю.
Скрипт не удаляет ваши локальные коммиты и не перезаписывает GitHub.
Сначала согласуйте историю (например, через отдельный клон GitHub
и перенос исходников). Не используйте --force.
'@
    }
    else {
        Write-Host 'Локальная main содержит всю историю GitHub/main.' -ForegroundColor Green
    }

    Write-Host '[4/7] Подготовка исходников для коммита...' -ForegroundColor Cyan
    # Служебные файлы, публикацию и финансовые базы не включаем в индекс,
    # даже если для них пока нет правил в .gitignore.
    $addArgs = @(
        '-C', $ProjectPath, 'add', '-A', '--', '.',
        ':(exclude,glob)**/publish/**', ':(exclude,glob)**/bin/**',
        ':(exclude,glob)**/obj/**', ':(exclude,glob)**/.vs/**',
        ':(exclude,glob)**/*.zip', ':(exclude,glob)**/*.db',
        ':(exclude,glob)**/*.db-*', ':(exclude,glob)**/*.sqlite*',
        ':(exclude,glob)**/.env*', ':(exclude,glob)**/*.pem',
        ':(exclude,glob)**/*.pfx', ':(exclude,glob)**/*.key'
    )
    $null = Invoke-GitChecked -Step 'git add' -GitArgs $addArgs
    $staged = Invoke-GitChecked -Step 'просмотр staged файлов' -GitArgs @('-C', $ProjectPath, 'diff', '--cached', '--name-only')
    $paths = @($staged -split '[\r\n]+' | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
    $sensitive = @($paths | Where-Object {
        $_ -match '(^|/)(publish|bin|obj|\.vs)/' -or
        $_ -match '(?i)(\.db(-.*)?|\.sqlite\w*|\.zip|\.pfx|\.pem|\.key)$' -or
        $_ -match '(^|/)\.env'
    })
    if ($sensitive.Count -gt 0) {
        throw "В индексе Git обнаружены нежелательные файлы: $($sensitive -join ', '). Уберите их из staged перед публикацией."
    }

    $deletions = Invoke-GitChecked -Step 'проверка удаляемых файлов' -GitArgs @('-C', $ProjectPath, 'diff', '--cached', '--name-only', '--diff-filter=D')
    if (-not [string]::IsNullOrWhiteSpace($deletions)) {
        Write-Host 'Отмечены удаления отслеживаемых файлов:' -ForegroundColor Yellow
        Write-Host $deletions
        if (-not $AllowDeletes) {
            throw "Публикация остановлена: удаления нужно проверить. Если они запланированы, запустите .\UploadInto_GitHub_FinanceTracker.ps1 -AllowDeletes. Если нет, восстановите отсутствующие файлы из GitHub."
        }
        Write-Host 'Удаления явно разрешены параметром -AllowDeletes.' -ForegroundColor Yellow
    }

    if ($paths.Count -gt 0) {
        Write-Host ('Подготовлено файлов/изменений: {0}' -f $paths.Count)
        $commit = Invoke-GitChecked -Step 'создание коммита' -GitArgs @('-C', $ProjectPath, 'commit', '-m', 'Update FinanceTracker')
        Write-Host $commit
    }
    else {
        Write-Host 'Нет новых изменений для коммита.'
    }

    Write-Host '[5/7] Пробная отправка без --force...' -ForegroundColor Cyan
    $dry = Invoke-GitChecked -Step 'git push --dry-run' -GitArgs @('-C', $ProjectPath, 'push', '--porcelain', '--dry-run', 'origin', 'main')
    if (-not [string]::IsNullOrWhiteSpace($dry)) { Write-Host $dry }

    Write-Host '[6/7] Обычная отправка main в GitHub...' -ForegroundColor Cyan
    $push = Invoke-GitChecked -Step 'git push' -GitArgs @('-C', $ProjectPath, 'push', '--porcelain', '-u', 'origin', 'main')
    if (-not [string]::IsNullOrWhiteSpace($push)) { Write-Host $push }
    Write-Host 'GitHub обновлён без переписывания истории.' -ForegroundColor Green

    Write-Host '[7/7] Создание ZIP из готового EXE...' -ForegroundColor Cyan
    $versionSuffix = ''
    $readmePath = Join-Path $ProjectPath 'README.md'
    if (Test-Path -LiteralPath $readmePath -PathType Leaf) {
        $readme = Get-Content -LiteralPath $readmePath -Raw -Encoding UTF8
        if ($readme -match 'Текущая\s+описываемая\s+версия\s*:\s*\**(v?\d+(?:\.\d+){1,3})') {
            $versionSuffix = $Matches[1]
            if (-not $versionSuffix.StartsWith('v')) { $versionSuffix = 'v' + $versionSuffix }
        }
    }
    $archiveName = if ($versionSuffix) { "FinanceTracker-$versionSuffix-win-x64.zip" } else { 'FinanceTracker-win-x64.zip' }
    $archivePath = Join-Path $ProjectPath $archiveName

    # build-release.ps1 собирает PublishSingleFile=true: для релиза нужен EXE.
    # В папке publish может сохраниться FinanceTracker_backup_*.zip с личной
    # финансовой базой, поэтому НЕ архивируем весь publish.
    Compress-Archive -LiteralPath $ExecutablePath -DestinationPath $archivePath -Force -ErrorAction Stop
    if (-not (Test-Path -LiteralPath $archivePath -PathType Leaf)) {
        throw "Создание архива не подтверждено: $archivePath"
    }

    Write-Host "ZIP готов: $archivePath" -ForegroundColor Green
    Write-Host ''
    Write-Host 'ГОТОВО: GitHub обновлён, архив создан.' -ForegroundColor Green
    Write-Host 'Теперь можно запустить .\SyncREPO_GitHub-To-GitFlic.ps1'
    exit 0
}
catch {
    Write-Host ''
    Write-Host 'ПУБЛИКАЦИЯ ОСТАНОВЛЕНА:' -ForegroundColor Red
    Write-Host $_.Exception.Message -ForegroundColor Red
    exit 1
}
