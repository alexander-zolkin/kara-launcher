# RT fix

Kara Launcher puts these programs in place of the build's own on NVIDIA cards. Each is the build's own replacement shader with every ray query made opaque: an `OPAQUE_RAYS` macro (`force_opaque` for run-time flags) sets `RAY_FLAG_FORCE_OPAQUE` and clears `RAY_FLAG_FORCE_NON_OPAQUE` in each `RayQuery<…>` template and each `TraceRayInline` call, so the ray never walks non-opaque candidates; queries that already cull non-opaque geometry are left as they are. Their non-opaque candidate walks hang NVIDIA cards (`DXGI_ERROR_DEVICE_HUNG`, seen on an RTX 4080); the same change for Larp is [larpcity/larp#3813](https://github.com/larpcity/larp/pull/3813), issue [#486](https://github.com/larpcity/larp/issues/486). The cost: alpha-tested geometry (foliage, glass) is solid to these rays, so its RT shadows are a little denser.

| Folder | Build | Its sources |
| --- | --- | --- |
| `vodka-0.6.3/` | [VODKA](https://github.com/skuza-oss/vodka) 0.6.3 (`shaders/replace`, unchanged since 0.5.5) | release asset `kara-rtfix-vodka-0.6.3.zip` (launcher 1.0.0) |
| `bandaid-1.0.7/` | [Bandaid](https://github.com/dasidk/bandaid) 1.0.7 (`src\shaders\replace` of its release package) | release asset `kara-rtfix-bandaid-1.0.7.zip` (launcher 1.1.0) |
| `vodka-0.7.0/` | VODKA 0.7.0: 3 programs changed upstream (`a1b20bc47e3c9597`, `e8c962358d862e3f`, `afeea48bbb9913ad`), the other 8 are those of 0.6.3 | `lib/` (launcher 1.3.0) |

Since 1.3.0 the launcher carries its fixes inside the exe: [`lib/`](lib/index.tsv) holds them named by the SHA-256 of the build's own program (`bin\shader-replace\<id>.compute.dxil`), so one fix serves every release that ships the same program. A program it has no fix for is patched and compiled on the user's PC when the Windows SDK's `dxc.exe` is there (same patch, same flags as below); otherwise that build installs without the fix.

| Program | What it is |
| --- | --- |
| `3592426e3e9142d8`, `36f04a4ed0ad1d9b`, `6d7fe7745ab9c6d8`, `b58eb3ca6ee46427`, `f22a76fcb967ee59`, `41d9434155880e8a`, `9ac4b1d124bf5473` | RT light and its shadow rays |
| `a1b20bc47e3c9597`, `17829ac71aab4e8d`, `e8c962358d862e3f`, `afeea48bbb9913ad` | RTDistantShadowTrace (distant RT shadows) |

Build (gives the 11 `.dxil` files of each release zip byte for byte; both builds compile their replacements with the same flags):

```powershell
$dxc = 'C:\Program Files (x86)\Windows Kits\10\bin\10.0.22621.0\x64\dxc.exe'   # dxcompiler 1.6.2112
Get-ChildItem *.compute.hlsl | ForEach-Object { & $dxc -nologo -T cs_6_6 -E main -HV 2021 -O3 -Qstrip_reflect $_.FullName -Fo ($_.FullName -replace '\.hlsl$', '.dxil') }
```

The launcher copies the originals to `bin\shader-replace-orig` before it puts these in `bin\shader-replace`; copying them back undoes the fix. GPL-3.0, as VODKA and Bandaid.