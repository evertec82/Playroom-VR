<#
.SYNOPSIS
  Read-only call-stack sampler for one thread of a running process (DbgHelp StackWalk64).
  Each sample: suspend the thread, walk up to -Depth frames, resume. Writes one line per sample:
  "module+0xoffset;module+0xoffset;..." (leaf first). Aggregate with Tools/aggregate_stacks.py.
.EXAMPLE
  powershell -File Tools\sample_stacks.ps1 -Samples 2000 -Out Logs\stacks.txt
#>
param([string]$ProcessName = 'AstroPlayroom', [int]$ThreadId = 0, [int]$Samples = 2000, [int]$IntervalMs = 2,
      [int]$Depth = 40, [string]$Out = 'Logs\stacks.txt')

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class StackSampler {
    [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32.dll")] public static extern IntPtr OpenThread(int access, bool inherit, int id);
    [DllImport("kernel32.dll")] public static extern int SuspendThread(IntPtr h);
    [DllImport("kernel32.dll")] public static extern int ResumeThread(IntPtr h);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool GetThreadContext(IntPtr h, IntPtr ctx);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr m, string name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryW(string name);
    [DllImport("dbghelp.dll")] public static extern bool SymInitialize(IntPtr proc, IntPtr path, bool invade);
    [DllImport("dbghelp.dll")] public static extern bool SymCleanup(IntPtr proc);
    [DllImport("dbghelp.dll")] static extern bool StackWalk64(int machine, IntPtr proc, IntPtr thread, IntPtr frame,
        IntPtr ctx, IntPtr readMem, IntPtr funcTable, IntPtr moduleBase, IntPtr translate);

    static IntPtr s_funcTable, s_moduleBase;
    public static void Init() {
        IntPtr dbg = LoadLibraryW("dbghelp.dll");
        s_funcTable = GetProcAddress(dbg, "SymFunctionTableAccess64");
        s_moduleBase = GetProcAddress(dbg, "SymGetModuleBase64");
    }

    // Returns up to maxFrames return addresses (leaf first). The thread must be suspended.
    public static long[] Walk(IntPtr proc, IntPtr thread, int maxFrames) {
        IntPtr rawCtx = Marshal.AllocHGlobal(1232 + 16);
        IntPtr frame = Marshal.AllocHGlobal(512);
        try {
            IntPtr ctx = new IntPtr((rawCtx.ToInt64() + 15) & ~15L);
            for (int i = 0; i < 1232; i += 8) Marshal.WriteInt64(ctx, i, 0);
            for (int i = 0; i < 512; i += 8) Marshal.WriteInt64(frame, i, 0);
            Marshal.WriteInt32(ctx, 0x30, 0x10000B); // CONTEXT_FULL (AMD64)
            if (!GetThreadContext(thread, ctx)) return new long[0];
            long rip = Marshal.ReadInt64(ctx, 0xF8), rsp = Marshal.ReadInt64(ctx, 0x98), rbp = Marshal.ReadInt64(ctx, 0xA0);
            // STACKFRAME64: AddrPC @0, AddrReturn @16, AddrFrame @32, AddrStack @48 (ADDRESS64: Offset, Segment, Mode@+12)
            Marshal.WriteInt64(frame, 0, rip);  Marshal.WriteInt32(frame, 12, 3);
            Marshal.WriteInt64(frame, 32, rbp); Marshal.WriteInt32(frame, 44, 3);
            Marshal.WriteInt64(frame, 48, rsp); Marshal.WriteInt32(frame, 60, 3);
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

$p = Get-Process $ProcessName -ErrorAction Stop | Select-Object -First 1
if ($ThreadId -eq 0) {
    $t1 = @{}; foreach ($th in $p.Threads) { try { $t1[$th.Id] = $th.TotalProcessorTime.TotalMilliseconds } catch {} }
    Start-Sleep -Seconds 2; $p.Refresh()
    $ThreadId = ($p.Threads | ForEach-Object { try { [pscustomobject]@{ Id = $_.Id; D = $_.TotalProcessorTime.TotalMilliseconds - $t1[$_.Id] } } catch {} } |
        Sort-Object D -Descending | Select-Object -First 1).Id
}
"thread $ThreadId"
$mods = $p.Modules | ForEach-Object { [pscustomobject]@{ Name = $_.ModuleName; Base = $_.BaseAddress.ToInt64(); End = $_.BaseAddress.ToInt64() + $_.ModuleMemorySize } }
function Format-Address([long]$a) {
    foreach ($m in $mods) { if ($a -ge $m.Base -and $a -lt $m.End) { return '{0}+0x{1:x}' -f $m.Name, ($a - $m.Base) } }
    return '?+0x{0:x}' -f $a
}
[StackSampler]::Init()
$hp = [StackSampler]::OpenProcess(0x0400 -bor 0x0010, $false, $p.Id) # QUERY_INFORMATION | VM_READ
if (-not [StackSampler]::SymInitialize($hp, [IntPtr]::Zero, $true)) { throw 'SymInitialize failed' }
$ht = [StackSampler]::OpenThread(0x0002 -bor 0x0008 -bor 0x0040, $false, $ThreadId)
$lines = New-Object System.Collections.Generic.List[string]
for ($i = 0; $i -lt $Samples; $i++) {
    [void][StackSampler]::SuspendThread($ht)
    try { $frames = [StackSampler]::Walk($hp, $ht, $Depth) } finally { [void][StackSampler]::ResumeThread($ht) }
    if ($frames.Length -gt 0) { $lines.Add((($frames | ForEach-Object { Format-Address $_ }) -join ';')) }
    Start-Sleep -Milliseconds $IntervalMs
}
[void][StackSampler]::SymCleanup($hp); [void][StackSampler]::CloseHandle($ht); [void][StackSampler]::CloseHandle($hp)
$lines | Set-Content -Path $Out -Encoding ASCII
"samples written: $($lines.Count) -> $Out"
