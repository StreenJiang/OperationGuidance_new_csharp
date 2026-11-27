param(
    [string]$ProcessName = "OperationGuidance_new",
    [int]$Minutes = 30,
    [int]$IntervalSeconds = 5
)

$native = @'
using System;
using System.Runtime.InteropServices;
public static class Native {
    [DllImport("user32.dll")]
    public static extern uint GetGuiResources(IntPtr hProcess, uint uiFlags);
}
'@
Add-Type -TypeDefinition $native

$deadline = (Get-Date).AddMinutes($Minutes)
Write-Host "time`tpid`tGDI`tworkingSetMB"
while ((Get-Date) -lt $deadline) {
    $p = Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -eq $p) {
        Write-Host "process not found: $ProcessName"
        break
    }
    $gdi = [Native]::GetGuiResources($p.Handle, 0)
    $ws = [math]::Round($p.WorkingSet64 / 1MB, 1)
    Write-Host ("{0}`t{1}`t{2}`t{3}" -f (Get-Date -Format "HH:mm:ss"), $p.Id, $gdi, $ws)
    Start-Sleep -Seconds $IntervalSeconds
}
