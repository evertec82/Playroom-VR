<#
.SYNOPSIS
  Read-only profile of a short busy period of the running game (for example entering a world):
  every -IntervalMs it measures per-thread CPU time, the process's disk reads, and walks the call stacks of the
  -Top busiest threads (DbgHelp StackWalk64). Writes <Out>\threads.csv, <Out>\io.csv and <Out>\stacks.txt
  ("tid;module+off;module+off;...", leaf first). Summarise with Tools\aggregate_stacks.py per thread.
.EXAMPLE
  powershell -File Tools\sample_load.ps1 -Seconds 20 -Out Logs\load_profile
#>
param([string]$ProcessName = 'AstroPlayroom', [int]$Seconds = 20, [int]$IntervalMs = 100, [int]$Top = 4,
      [int]$Depth = 32, [string]$Out = 'Logs\load_profile')

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class LoadSampler {
    [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32.dll")] public static extern IntPtr OpenThread(int access, bool inherit, int id);
    [DllImport("kernel32.dll")] public static extern int SuspendThread(IntPtr h);
    [DllImport("kernel32.dll")] public static extern int ResumeThread(IntPtr h);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool GetThreadContext(IntPtr h, IntPtr ctx);
    [DllImport("kernel32.dll")] public static extern bool GetProcessIoCounters(IntPtr h, out IO_COUNTERS c);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr m, string name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryW(string name);
    [DllImport("dbghelp.dll")] public static extern bool SymInitialize(IntPtr proc, IntPtr path, bool invade);
    [DllImport("dbghelp.dll")] public static extern bool SymCleanup(IntPtr proc);
    [DllImport("dbghelp.dll")] static extern bool StackWalk64(int machine, IntPtr proc, IntPtr thread, IntPtr frame,
        IntPtr ctx, IntPtr readMem, IntPtr funcTable, IntPtr moduleBase, IntPtr translate);
    [StructLayout(LayoutKind.Sequential)] public struct IO_COUNTERS {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }
    static IntPtr s_funcTable, s_moduleBase;
    public static void Init() {
        IntPtr dbg = LoadLibraryW("dbghelp.dll");
        s_funcTable = GetProcAddress(dbg, "SymFunctionTableAccess64");
        s_moduleBase = GetProcAddress(dbg, "SymGetModuleBase64");
    }
    public static long[] Walk(IntPtr proc, IntPtr thread, int maxFrames) {
        IntPtr rawCtx = Marshal.AllocHGlobal(1232 + 16);
        IntPtr frame = Marshal.AllocHGlobal(512);
        try {
            IntPtr ctx = new IntPtr((rawCtx.ToInt64() + 15) & ~15L);
            for (int i = 0; i < 1232; i += 8) Marshal.WriteInt64(ctx, i, 0);
            for (int i = 0; i < 512; i += 8) Marshal.WriteInt64(frame, i, 0);
            Marshal.WriteInt32(ctx, 0x30, 0x10000B);
            if (!GetThreadContext(thread, ctx)) return new long[0];
            Marshal.WriteInt64(frame, 0, Marshal.ReadInt64(ctx, 0xF8));  Marshal.WriteInt32(frame, 12, 3);
            Marshal.WriteInt64(frame, 32, Marshal.ReadInt64(ctx, 0xA0)); Marshal.WriteInt32(frame, 44, 3);
            Marshal.WriteInt64(frame, 48, Marshal.ReadInt64(ctx, 0x98)); Marshal.WriteInt32(frame, 60, 3);
            var list = new System.Collections.Generic.List<long>();
            for (int n = 0; n < maxFrames; n++) {
                if (!StackWalk64(0x8664, proc, thread, frame, ctx, IntPtr.Zero, s_funcTable, s_moduleBase, IntPtr.Zero)) break;
                long pc = Marshal.ReadInt64(frame, 0);
                if (pc == 0) break;
                list.Add(pc);
            }
            return list.ToArray();
        } finally { Marshal.FreeHGlobal(rawCtx); Marshal.FreeHGlobal(frame); }
    }
}
'@

New-Item -ItemType Directory -Force $Out | Out-Null
$p = Get-Process $ProcessName -ErrorAction Stop | Select-Object -First 1
$mods = $p.Modules | ForEach-Object { [pscustomobject]@{ Name = $_.ModuleName; Base = $_.BaseAddress.ToInt64(); End = $_.BaseAddress.ToInt64() + $_.ModuleMemorySize } }
function Format-Address([long]$a) {
    foreach ($m in $mods) { if ($a -ge $m.Base -and $a -lt $m.End) { return '{0}+0x{1:x}' -f $m.Name, ($a - $m.Base) } }
    return '?+0x{0:x}' -f $a
}
[LoadSampler]::Init()
$hp = [LoadSampler]::OpenProcess(0x0400 -bor 0x0010, $false, $p.Id)
[void][LoadSampler]::SymInitialize($hp, [IntPtr]::Zero, $true)
$threadRows = New-Object System.Collections.Generic.List[string]; $threadRows.Add('t_ms,tid,cpu_ms')
$ioRows = New-Object System.Collections.Generic.List[string]; $ioRows.Add('t_ms,read_bytes,read_ops')
$stackRows = New-Object System.Collections.Generic.List[string]
$prev = @{}
$sw = [Diagnostics.Stopwatch]::StartNew()
"sampling $Seconds s (pid $($p.Id))"
while ($sw.Elapsed.TotalSeconds -lt $Seconds) {
    $p.Refresh()
    if ($p.HasExited) { break }
    $t = [int]$sw.Elapsed.TotalMilliseconds
    $io = New-Object LoadSampler+IO_COUNTERS
    if ([LoadSampler]::GetProcessIoCounters($hp, [ref]$io)) { $ioRows.Add("$t,$($io.ReadTransferCount),$($io.ReadOperationCount)") }
    $deltas = foreach ($th in $p.Threads) {
        try { $c = $th.TotalProcessorTime.TotalMilliseconds } catch { continue }
        $d = if ($prev.ContainsKey($th.Id)) { $c - $prev[$th.Id] } else { 0 }
        $prev[$th.Id] = $c
        if ($d -gt 0) { $threadRows.Add("$t,$($th.Id),$([math]::Round($d,1))") }
        [pscustomobject]@{ Id = $th.Id; D = $d }
    }
    foreach ($th in ($deltas | Sort-Object D -Descending | Select-Object -First $Top)) {
        if ($th.D -le 0) { continue }
        $ht = [LoadSampler]::OpenThread(0x0002 -bor 0x0008 -bor 0x0040, $false, $th.Id)
        if ($ht -eq [IntPtr]::Zero) { continue }
        [void][LoadSampler]::SuspendThread($ht)
        try { $frames = [LoadSampler]::Walk($hp, $ht, $Depth) } finally { [void][LoadSampler]::ResumeThread($ht) }
        [void][LoadSampler]::CloseHandle($ht)
        if ($frames.Length) { $stackRows.Add("$($th.Id);" + (($frames | ForEach-Object { Format-Address $_ }) -join ';')) }
    }
    Start-Sleep -Milliseconds $IntervalMs
}
[void][LoadSampler]::SymCleanup($hp); [void][LoadSampler]::CloseHandle($hp)
$threadRows | Set-Content "$Out\threads.csv" -Encoding ASCII
$ioRows | Set-Content "$Out\io.csv" -Encoding ASCII
$stackRows | Set-Content "$Out\stacks.txt" -Encoding ASCII
"done: $($stackRows.Count) stack samples -> $Out"
