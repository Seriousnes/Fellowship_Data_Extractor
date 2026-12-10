# Generating Fellowship's .usmap Statically

The code is in `src/FellowshipExtractor/Usmap/`. Counts are from the build they were first read on.

## Why this exists

Fellowship's cooked packages set `PKG_UnversionedProperties`: the payload is a presence bitmask plus raw values, with no field names or types. Without mappings, CUE4Parse throws `MappingException` from the `IoPackage` constructor. A sample of 302 packages spread across the whole content set gave 0 parsed, 302 failed.

No `.usmap` ships in the build, and Fellowship is not in TheNaeem's Unreal-Mappings-Archive (checked 2026-08-01). Every mainstream generator (UE4SS, UnrealMappingsDumper, Dumper-7) injects into the running process, which Fellowship's EAC kernel driver blocks.

So the mappings are recovered **statically from `fellowship-Win64-Shipping.exe`**. No process, no driver, no account risk, and it survives every patch.

## Why static recovery is viable here

Measured before committing to the approach:

- The binary is **not packed**: ten normal PE sections, `ImageBase 0x140000000`, printable-byte density a uniform 24-38% across all 169 MB.
- **79%** of the 49,682 native type names from `global.utoc` appear as literals in the exe once you allow the C++ prefix. The absent remainder is editor-only modules (`*Commandlet`, `*Factory`, `ACLPluginEditor`) never linked into a shipping build and not needed for cooked assets.
- Generated property records are present in `.rdata` with recognisable shape.
- The `.pdata` exception directory gives exact bounds for every function, which is what makes decoding `Z_Construct_*` bodies safe.

## Recovered layouts

**These came from this specific fork. Re-derive them if the game updates its engine.** The method: find a property whose owner you know (`FGameplayTag.TagName` works well), locate its name literal, compute its virtual address, find pointers to it, and read the fields around each hit.

### `FPropertyParamsBase` - `.rdata`, 56 bytes

| Offset | Field |
| --- | --- |
| 0x00 | `const char* NameUTF8` |
| 0x08 | `const char* RepNotifyFunc`, usually null |
| 0x10 | `EPropertyFlags`, u64 CPF mask |
| 0x18 | `EPropertyGenFlags` type tag |
| 0x1C | `EObjectFlags`, always `0x45` for generated properties |
| 0x30 | `ArrayDim` |
| 0x38 | type-resolution function pointer, on variants that have one |

70,438 records recover, and **every one is referenced by some `PropPointers[]` array**. That total-coverage check is the scanner's own gap detector: any array entry that does not resolve to a known record is a scanner bug, and it surfaces immediately.

### `FStructParams` - `.data`, not `.rdata`, 56 bytes

| Offset | Field |
| --- | --- |
| 0x00 / 0x08 / 0x10 | OuterFunc / SuperFunc / StructOpsFunc |
| 0x18 | `const char* NameUTF8` |
| 0x20 | `PropertyArray` |
| 0x28 | u16 property count |
| 0x2A | u16 sizeof |
| 0x2C | u32 alignof |
| 0x30 | `EObjectFlags` `0x45` |

Being in `.data` rather than `.rdata` is the single most time-wasting surprise here. Scan both.

Verified against two adjacent records: `FGameplayTag` reads count 1, sizeof 8, align 4; `FGameplayTagContainer` reads count 4, sizeof 32, align 8, which matches one `FName` and two `TArray`s respectively.

**Accept `count == 0`.** A struct that adds no properties of its own - `FPoseLink` over `FPoseLinkBase`, `FDeprecateSlateVector2D` over `FVector2f` - still has a params record, and that record is the only place its name is written. Rejecting them drops 1,018 structs and, worse, leaves their `Z_Construct` unresolvable, which is where wrong type names come from. With no property run to validate against, require the null property array UHT emits in that case.

### `FClassParams` - carries no name

| Offset | Field |
| --- | --- |
| 0x00 | NoRegisterFunc |
| 0x08 | config name (`"Engine"`, `"Game"`), may be null |
| 0x18 | dependency singletons; **first entry is the base class** |
| 0x28 | `PropertyArray` |

Class names live in a separate registration table storing the C++ identifier as **UTF-16**, joined by the NoRegister pointer. UE strips the prefix at registration: the binary holds `UCRTalentData`, the UClass is `CRTalentData`. Strip a leading `U`/`A`/`F`/`E` followed by an uppercase letter.

Require the dependency singleton list to resolve to a code address. Without that check the scan yields 18,991 candidates for 3,671 distinct names and admits a **phantom `Object` with a borrowed `EntryPoint` property**, which sits at the root of every class chain and shifts every index. With it, 3,824 candidates and `Object` correctly reports zero properties.

## The six traps

Ranked by time lost. Every one produces *plausible output with no error*.

1. **`EPropertyGenFlags` packs modifiers above the type.** Mask the low 6 bits (`0x3F`). A bitfield bool reads `0x4C` (`Bool | NativeBool`), an object pointer `0x92`. An unmasked validity check silently drops every modified property, truncating the class that owns it. This alone cost `UTexture` 12 of its 19 properties; fixing it recovered 1,594 additional structs.
2. **The RIP scan must stop at the end of the function.** Take the bound from the `.pdata` exception directory. A constructor whose own params record was not recovered otherwise runs on into the next function and adopts *its* type: `FPoseLink` resolved to `PoseLinkBase`, `FDeprecateSlateVector2D` to `FontSdfSettings`. Bounding the scan and recovering zero-property structs together took wrong struct types from **362 to 3**, and the surviving three are Wwise iOS/Mac/tvOS structs a Windows build does not link.
3. **UHT emits a map's value property before its key.** usmap wants key first. Folding the run in array order reverses every map: graded against a fixture, **153** shared map properties read backwards, and the 38 that looked right only did so because their key and value types were identical.
4. **`TEnumAsByte<E>` is a Byte record carrying an enum function.** usmap spells it as `EnumProperty` with a `ByteProperty` inner. Emitting a bare byte consumes the wrong width and desynchronises everything after it.
5. **Struct and enum constructors are absent from the class registration table**, so struct type references resolve to null. Recover them by decoding the function body (below).
6. **Container elements are separate records placed immediately before their container.** `TArray` contributes 2 entries, `TMap` 3, an enum 2, and a map's key inner is named `<Name>_Key`. Fold them into a tree before writing schemas or every count and index is wrong. `FGameplayTagContainer` raw is `[GameplayTags:Struct, GameplayTags:Array, ParentTags:Struct, ParentTags:Array]` and must collapse to 2 properties.

Only read `+0x38` for variants that actually declare a type function. For base-only records that offset is the next record's first field, which manufactures nonsense type references on Int and Float properties.

## Resolving struct and enum names

Decode the `Z_Construct_*` body. Scan from its entry to the end of its `.pdata` range, capped at ~320 bytes, for a RIP-relative `lea`/`mov`:

- `REX.W` prefix: `(b[i] & 0xF8) == 0x48`
- opcode `0x8D` (lea) or `0x8B` (mov)
- ModRM RIP-relative: `(b[i+2] & 0xC7) == 0x05`
- `target = VA(i + 7) + int32_at(i + 3)`

Match the target against params records whose names you already have. Decode only the functions a property actually references, which is ~2,900 short reads instead of sweeping 128 MB of `.text`. Resolving fewer functions than an unbounded scan is the point: an unresolved name is honest, a neighbour's name is not.

## Validation

Use a published usmap from another UE5 title purely as a fixture. Engine and plugin types are identical across titles, so one run grades thousands of schemas.

**Grade each dimension separately.** Names and order agreeing says nothing about the types underneath, and that is exactly where the faults were. Three independent counts:

- **6,277** shared schemas have identical property names in identical order; 22 differ in order only.
- **5,787** struct-typed properties name the same struct; 3 differ.
- **199** map properties agree on key and value type; 0 reversed.

Plus value-level checks: `GameplayAbility` matches a GAS-based fixture exactly, all 30 properties in order; a Fellowship `Texture2D` dumped with the generated mappings yields values identical to the same asset dumped with the fixture (`ImportedSize: X: 64, Y: 64`, `LightingGuid: 0D54BFE3413D2A05...`).

**When ours and the fixture disagree, the fixture is not automatically right** - it is a different engine version. `SlateBrush` is one of the 22 reordered, and ours is the order that holds for this build: every field of a decoded `UIIconTexture` carries a semantically appropriate value and `ResourceObject` resolves to the icon named after the ability that owns it. Settle these on the values, not on the fixture.

Walking one struct's or class's property array slot by slot, with the reason each run ended, diagnoses truncation and shows the raw `[value, key, map]` emission order for maps.

Comparing **super chains** localises a fault fast. When `Texture2D` and `StreamableRenderAsset` matched but `Texture` read 7 against the fixture's 19, the defect was provably in property recovery for that one class rather than anywhere in the chain around it.

**Do not filter tool output with a pattern that can match your data.** `Select-String -NotMatch "warning"` silently deleted the line for a property called `AbilityWarningsMap`, which manufactured a convincing phantom gap at schema index 5 and cost a full investigation. Write to a file and read the file.

## Output

`usmap` writes version 0 (Initial), **uncompressed on purpose** so it stays inspectable, then round-trips it through CUE4Parse's `UsmapParser` so a malformed container fails at generation.

First measured: 9,740 schemas from 5,688 structs and 3,824 classes, ~1.1 MB.

Schemas hold **own** properties only; inherited ones come through the super chain. A base class declaring no properties has no `FClassParams` property array and so is never found by the scan, which leaves the chain dangling. Synthesize an empty schema for any super name that is referenced but absent.

```
u16 magic 0x30C4 | u8 version | u8 compression | u32 compressedSize | u32 decompressedSize
u32 nameCount   -> [u8 length, ASCII bytes]
u32 enumCount   -> [i32 nameIdx, u8 valueCount, i32 valueNameIdx...]
u32 schemaCount -> [i32 nameIdx, i32 superIdx (-1 none), u16 propCount, u16 serializableCount,
                    [u16 index, u8 arrayDim, i32 nameIdx, PropertyType]...]
PropertyType = u8 type, then:
  Enum   -> inner PropertyType, i32 enumNameIdx
  Struct -> i32 structNameIdx
  Array/Set/Optional -> inner
  Map    -> key inner, value inner
```

## Enums

`EnumScanner` reads each `FEnumParams` record in the image: its name, C++ type and member array. `usmap` writes one table per enum name, from the declaration with the most members. A table is indexed by ordinal. The `_MAX` member is dropped, members with ordinals 0 to 254 are written, and a gap between them holds the ordinal as text. The export and `dump` both read cooked assets end to end with these mappings.
