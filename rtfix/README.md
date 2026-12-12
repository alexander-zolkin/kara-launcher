# RT fix for VODKA 0.6.3

The 11 programs here are VODKA 0.6.3's own replacement shaders (`shaders/replace` of [skuza-oss/vodka](https://github.com/skuza-oss/vodka) v0.6.3; unchanged since v0.5.5) with every ray query made opaque: an `OPAQUE_RAYS` macro (`force_opaque` for run-time flags) sets `RAY_FLAG_FORCE_OPAQUE` and clears `RAY_FLAG_FORCE_NON_OPAQUE` in each `RayQuery<…>` template and each `TraceRayInline` call, so the ray never walks non-opaque candidates; queries that already cull non-opaque geometry are left as they are. Their non-opaque candidate walks hang NVIDIA cards (`DXGI_ERROR_DEVICE_HUNG`, seen on an RTX 4080); the same change for Larp is [larpcity/larp#3813](https://github.com/larpcity/larp/pull/3813), issue [#486](https://github.com/larpcity/larp/issues/486). The cost: alpha-tested geometry (foliage, glass) is solid to these rays, so its RT shadows are a little denser.

| Program | What it is |
| --- | --- |
| `3592426e3e9142d8`, `36f04a4ed0ad1d9b`, `6d7fe7745ab9c6d8`, `b58eb3ca6ee46427`, `f22a76fcb967ee59`, `41d9434155880e8a`, `9ac4b1d124bf5473` | RT light and its shadow rays |
| `a1b20bc47e3c9597`, `17829ac71aab4e8d`, `e8c962358d862e3f`, `afeea48bbb9913ad` | RTDistantShadowTrace (distant RT shadows) |

Build (gives the 11 `.dxil` files of the release's `kara-rtfix-vodka-0.6.3.zip` byte for byte):

```powershell
$dxc = 'C:\Program Files (x86)\Windows Kits\10\bin\10.0.22621.0\x64\dxc.exe'   # dxcompiler 1.6.2112
Get-ChildItem *.compute.hlsl | ForEach-Object { & $dxc -nologo -T cs_6_6 -E main -HV 2021 -O3 -Qstrip_reflect $_.FullName -Fo ($_.FullName -replace '\.hlsl$', '.dxil') }
```

The launcher copies the originals to `bin\shader-replace-orig` before it puts these in `bin\shader-replace`; copying them back undoes the fix. GPL-3.0, as VODKA.