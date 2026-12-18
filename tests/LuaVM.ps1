param([Parameter(Mandatory=$true)][string]$Game)
$ErrorActionPreference='Stop'
if ([IntPtr]::Size -ne 4){throw 'Use 32-bit Windows PowerShell'}
$lib=(Get-Item -LiteralPath "$Game\lua51_Win32.dll").FullName
if((Get-FileHash -LiteralPath $lib).Hash -ne 'B310EE97D2C847E9D48E50DC4147471DC4D8714767586CBE2C1B8CCDF397A212'){throw 'Lua version mismatch'}
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class PathVM {
  const string Lib=@"$lib";
  const CallingConvention C=CallingConvention.Cdecl;
  [DllImport(Lib,CallingConvention=C)] static extern IntPtr luaL_newstate();
  [DllImport(Lib,CallingConvention=C)] static extern void luaL_openlibs(IntPtr L);
  [DllImport(Lib,CallingConvention=C)] static extern int luaL_loadstring(IntPtr L,byte[] source);
  [DllImport(Lib,CallingConvention=C)] static extern int lua_pcall(IntPtr L,int args,int ret,int handler);
  [DllImport(Lib,CallingConvention=C)] static extern IntPtr lua_tolstring(IntPtr L,int pos,IntPtr size);
  [DllImport(Lib,CallingConvention=C)] static extern void lua_close(IntPtr L);
  public static string Check(string code) {
    var L=luaL_newstate();
    if(L==IntPtr.Zero) throw new Exception("Lua state unavailable");
    try {
      luaL_openlibs(L);
      if(luaL_loadstring(L,System.Text.Encoding.UTF8.GetBytes(code+"\0"))!=0 || lua_pcall(L,0,1,0)!=0)
        throw new Exception(Marshal.PtrToStringAnsi(lua_tolstring(L,-1,IntPtr.Zero)));
      return Marshal.PtrToStringAnsi(lua_tolstring(L,-1,IntPtr.Zero));
    } finally {lua_close(L);}
  }
}
"@
# Load the game runtime before testing a DLL which imports it.
[void][PathVM]::Check('return "ready"')
