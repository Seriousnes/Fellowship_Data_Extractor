# The export contract

**A document has everything a tooltip needs and nothing else.** A reference to another asset is the value behind it, or is
left out. A raw asset is read with `dump <filter>`.

Left out of `entities.jsonl`, which had reached 22.5 MB with them:

- the full cooked property set
- applied-effect class paths, whose coefficients and captured attributes are folded in. Global-cooldown, cooldown-base and
  charge entries have nothing to fold
- `{ CurveTable, RowName }` handles, replaced by the resolved number
- provenance: asset path, class, presentation row, default object name
- enum ordinals
- a `detail` line that repeats the description

## Changing the shape

A changed shape fails by dropping something without an error. Run the export, then:

```
dotnet run tools/compare-builds.cs -- <older build or export folder> <newer>
dotnet run tools/check-not-in-the-build.cs
```

For a change within one build, compare against a copy of that build's export folder made before the run.

| Invariant | Count when first measured |
| --- | --- |
| Every tuning row the old export reached is still reachable, as a named field or a constant | 12,218 rows, 0 lost |
| Every attribute the old export captured still appears in a `scalesOff` | 4,715 attributes, 0 lost |
| Every `{Token}` written in a description has a matching `placeholders` entry with a value | 396 tokens, 0 unresolved |
| Every `icon` names a texture in `output/ui/` | 1,728 references, 0 missing |
| `grep -c '/Game/\|/Script/' entities.jsonl` is 0 | no asset path in the export |

Three of those caught a loss that a clean build and a written file hid:

- The row check found a talent's second and third granted abilities dropped.
- The attribute check found **gameplay effects losing their own scaling**. An ability's comes from the effect it applies. An
  effect queried in its own right captures on itself, so `GameplayEffects.Captures(cdo)` is read for the entity as well
  as for the effects it references.
- The token check found `GA_Gunde_ExtraDotDamageBuff` declaring `Duration` and writing `{duration}`, so a placeholder is
  keyed by the spelling in the description.

A test that only looks for "wrote &lt;file&gt;" proves nothing about content. Read at least one record of each shape.

## Textures

A cooked texture is block-compressed GPU data. Decoding needs **`CUE4Parse-Conversion`** at the same version as
`CUE4Parse`. It brings SkiaSharp for encoding: `texture.Decode(ETexturePlatform.DesktopMobile)`, then
`decoded.Encode(ETextureFormat.Png, false, out var ext)`. The formats are Png, Jpeg, Tga and Dds.

The `ui/` tree had 2,702 textures, of which 2,695 exported: 1,121 `PF_DXT1`, 1,071 `PF_B8G8R8A8`, 489 `PF_DXT5`,
9 `PF_BC7`, 3 `PF_BC5`, 2 `PF_FloatRGBA`. The 7 that fail are `PF_Unknown` on `MP_*_Video` media streams. Only BC6H and BC7
need the native `Detex.dll`, **embedded in `CUE4Parse-Conversion`**: `DetexHelper.LoadDllAsync(path)` unpacks it, then
`Initialize(path)`.

Verify by looking at the image. A decoder given the wrong format still returns bytes.
