param(
    [string]$ApiBase = "http://localhost:5150",
    [string]$ChatId = "",
    [string]$Token = "",
    [string]$UserEmail = "jake@hivep.dev"
)

[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$Host.UI.RawUI.WindowTitle = "AFISOL HiveP - Gemini External Chat"

Write-Host "==================================================" -ForegroundColor DarkCyan
Write-Host "  AFISOL HiveP - Gemini External PowerShell Chat  " -ForegroundColor Cyan
Write-Host "  Type 'exit' or 'quit' to close this window.     " -ForegroundColor Gray
Write-Host "==================================================" -ForegroundColor DarkCyan
Write-Host ""

if ([string]::IsNullOrWhiteSpace($Token) -and -not [string]::IsNullOrWhiteSpace($env:HIVEP_AUTH_TOKEN)) {
    $Token = $env:HIVEP_AUTH_TOKEN
}

if ([string]::IsNullOrWhiteSpace($Token)) {
    try {
        $secPwd = Read-Host "Password for $UserEmail" -AsSecureString
        $plainPwd = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secPwd))
        $login = Invoke-RestMethod -Uri "$ApiBase/api/auth/login" -Method POST -ContentType "application/json" -Body (@{ email = $UserEmail; password = $plainPwd } | ConvertTo-Json)
        $Token = $login.token
    } catch {
        Write-Host "Failed to sign in to $ApiBase : $($_.Exception.Message)" -ForegroundColor Red
        exit 1
    }
}

$headers = @{ Authorization = "Bearer $Token" }

if ([string]::IsNullOrWhiteSpace($ChatId)) {
    try {
        $chats = Invoke-RestMethod -Uri "$ApiBase/api/v2/chats" -Headers $headers
        $gem = $chats | Where-Object { $_.name -match "Gemini" } | Select-Object -First 1
        if ($null -eq $gem) { $gem = $chats | Select-Object -First 1 }
        $ChatId = $gem.id
    } catch {
        Write-Host "Failed to load chats: $($_.Exception.Message)" -ForegroundColor Red
        exit 1
    }
}

Write-Host "Connected to Chat ID: $ChatId" -ForegroundColor DarkGray
Write-Host ""

$hivepExe = @(
    (Join-Path $PSScriptRoot "..\src\HiveP.Cli\bin\Debug\net10.0\hivep.exe"),
    (Join-Path $PSScriptRoot "..\src\HiveP.Cli\bin\Release\net10.0\hivep.exe")
) | Where-Object { Test-Path $_ } | Select-Object -First 1

if ($hivepExe -and -not [string]::IsNullOrWhiteSpace($ChatId)) {
    $env:HIVEP_SERVER = $ApiBase
    $env:HIVEP_AUTH_TOKEN = $Token
    & $hivepExe chat $ChatId
    exit $LASTEXITCODE
}

try {
    $history = Invoke-RestMethod -Uri "$ApiBase/api/chats/$ChatId/messages" -Headers $headers
    foreach ($m in $history) {
        if ($m.senderIsAgent) {
            Write-Host "$($m.senderName): $($m.content)" -ForegroundColor Cyan
        } else {
            Write-Host "$($m.senderName): $($m.content)" -ForegroundColor White
        }
    }
    Write-Host ""
} catch {
    Write-Host "Could not load chat history: $($_.Exception.Message)" -ForegroundColor Yellow
}

while ($true) {
    $inputMsg = Read-Host "You"
    if ([string]::IsNullOrWhiteSpace($inputMsg)) { continue }
    if ($inputMsg.Trim().ToLower() -in @("exit", "quit")) { break }

    try {
        $body = @{ content = $inputMsg } | ConvertTo-Json -Compress
        $resp = Invoke-RestMethod -Uri "$ApiBase/api/v2/chats/$ChatId/messages" -Method POST -Headers $headers -ContentType "application/json; charset=utf-8" -Body $body
        $replies = @()
        if ($resp.agentReplies) { $replies = @($resp.agentReplies) }
        elseif ($resp.agentReply) { $replies = @($resp.agentReply) }
        elseif ($resp.bobReply) { $replies = @($resp.bobReply) }
        foreach ($r in $replies) {
            if ($r -and $r.content) {
                Write-Host "$($r.senderName): $($r.content)" -ForegroundColor Cyan
                Write-Host ""
            }
        }
    } catch {
        Write-Host "Error sending message: $($_.Exception.Message)" -ForegroundColor Red
    }
}
