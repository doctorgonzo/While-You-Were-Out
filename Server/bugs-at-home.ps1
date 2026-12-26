# Lets the admin window's Bugs tab see the reports that have come home to this PC. cloud.ps1 -Admin runs it for as long as that window's open.
# It only reads, only answers this PC, and only the admin window's page: a website open in some browser can't send the header without asking
# first, and gets no answer to that.
param([System.Net.HttpListener]$listener, [string]$folder, [string]$page)
$named = '^bug-\d{8}-\d{6}-\d+-[0-9a-f]{8}\.html$'
while ($listener.IsListening) {
    try { $context = $listener.GetContext() } catch { break } # the window's closed
    $ask = $context.Request; $reply = $context.Response
    try {
        $reply.StatusCode = 404
        if ($ask.Headers['Origin'] -ne $page) { continue }
        $reply.Headers['Access-Control-Allow-Origin'] = $page
        $reply.Headers['Cache-Control'] = 'no-store'
        if ($ask.HttpMethod -eq 'OPTIONS') {
            $reply.Headers['Access-Control-Allow-Headers'] = 'X-WYWO-Admin'
            $reply.StatusCode = 204
            continue
        }
        if ($ask.HttpMethod -ne 'GET' -or $ask.Headers['X-WYWO-Admin'] -ne '1') { continue }
        $path = $ask.Url.AbsolutePath
        if ($path -eq '/admin/bugs') {
            $all = @(Get-ChildItem -LiteralPath $folder -File -Filter 'bug-*.html' -ErrorAction SilentlyContinue | Where-Object { $_.Name -cmatch $named } | ForEach-Object { '"' + $_.Name + '"' })
            $bytes = [Text.Encoding]::UTF8.GetBytes('{"names":[' + ($all -join ',') + ']}')
            $reply.ContentType = 'application/json'
        }
        else {
            $name = $path -creplace '^/admin/bugs/', ''
            $file = Join-Path $folder $name
            if ($name -cnotmatch $named -or -not (Test-Path -LiteralPath $file)) { continue }
            $bytes = [IO.File]::ReadAllBytes($file)
            if ($ask.Url.Query -eq '?top=1' -and $bytes.Length -gt 32768) { $bytes = $bytes[0..32767] }
            $reply.ContentType = 'text/html; charset=utf-8'
        }
        $reply.StatusCode = 200
        $reply.ContentLength64 = $bytes.Length
        $reply.OutputStream.Write($bytes, 0, $bytes.Length)
    }
    catch { } # they stopped listening, or the file's just been thrown out
    finally { try { $reply.Close() } catch { } }
}
