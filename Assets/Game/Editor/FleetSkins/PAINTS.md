# Fleet skins: the three paint designs

This is for anyone (or any other Claude chat) working on the machines. It covers the three paint designs in
the FleetSkins files and how they differ: colours, glass and styling.

The designs are more than recolours. Each one changes the geometry as well (cab shape, guards, buckets,
stripes, lights). That's why there is a separate mesh file per design: `<key>_d0` is Arctic, `<key>_d1` is
Quarry Pro and `<key>_d2` is Blackout. The pivots, rams and joint ranges are the same in all three, so a design
can be swapped without touching any gameplay.

**Picking a design:** in `Assets/Game/Editor/FleetSkins.cs`, `SkinPaint["<key>"] = 0 | 1 | 2`. Then rebuild:
Tools > FPS Base > Setup Project And Build Test Map.
The whole fleet is on **1 (Quarry Pro)** for now. A paint choice at the dealer would need one prefab per design
(the files are all already there), plus the chosen design saved with the vehicle.

## Colours and finish (exact values)

| | **0 Arctic** | **1 Quarry Pro** | **2 Blackout** |
|---|---|---|---|
| Body paint | `#E4E7E7` matte white | `#D6621D` orange | `#34383D` graphite |
| Accent (counterweight, cab frame) | `#2A2E33` charcoal | `#1F2124` near-black | `#18191B` satin black |
| Frame / chassis | `#1F2327` | `#1F2124` | `#141516` |
| Handrails | `#1F2327` | `#1F2124` | `#141516` (no rails on excavators) |
| Stripe | `#3A8FB7` ice-blue **band** | none | `#E8691C` orange **pinstripe** |
| Wear plates | `#4F5357` | `#55575A` | `#3D3F43` |
| Glass | `#1B2C39` "Blue smoke", opacity 0.62 | `#1F2D29` "Grey-green", opacity 0.62 | `#0C1014` "Limo black", opacity 0.74 |
| Paint roughness / metal | 0.72 / 0.05 (matte) | 0.68 / 0.10 | 0.70 / 0.18 (satin) |

Shared by all three: undercarriage `#2A2C2F`, steel `#3B3E43`, pins `#9AA1A8`, chrome rods `#E4E8EC`,
tyres `#151617`, seats `#202224`, track shoes `#B4B9BE`, lamp lens `#F4F7FF` (glows), amber `#FFB02E` (glows),
tail lamps `#B3261E`, screens `#0D2230` (glows blue).
In Unity, each design's materials are `Generated/Materials/M_Skin_<key>_d<n>_<name>`. Glass is HDRP transparent
and double-sided, and it casts no shadow.

## Styling: excavators (5 t, 20 t, 50 t, 100 t)

| | **Arctic** | **Quarry Pro** | **Blackout** |
|---|---|---|---|
| Cab (20 t class) | clean square box cab | square cab with a **full top guard and front bar guard** | **raked wedge cab** |
| Cab (other sizes) | that size's own cab | that size's own cab, with the guards | that size's own cab |
| Bucket | general purpose | **heavy-duty rock bucket**: 6 teeth, side wear plates, heel shroud | general purpose |
| Boom | plain, with the blue band | **beefed-up, with side plates** (20 t class) | plain, with orange pinstripes |
| Track roller guards | no | **full length** | no |
| Front blade (where fitted) | straight | straight | **curved** |
| Handrails | yes (charcoal) | yes | **none** |
| Roof | LED light bar | **amber beacon** | LED light bar, plus LED work lights |
| House corners / counterweight | rounded (house r 0.09, counterweight r 0.42, bulge 0.09) | squarer (0.05 / 0.26 / 0.06) | roundest (0.10 / 0.48 / 0.10) |

## Styling: trucks and wheeled machines (dump truck, ADTs, pickup, water, line, loaders, dozers, skid steers, semis, trailers)

| | **Arctic** | **Quarry Pro** | **Blackout** |
|---|---|---|---|
| Cab glass shape | square | square | **raked glass, sloped hood** |
| Trim | **chrome trim, sun visor, chrome step bars** | blacked-out | blacked-out, **LED brows, wheel flares** |
| Exhaust stacks | **chrome** | black | black |
| Protection | none | **roof guard, bull bar, guarded lamps, rock sliders**; HD bucket on the loaders | none |
| Roof | light bar | amber beacon | light bar |
| Stripe | ice-blue band | none | orange pinstripe |

## What's in the files

For each design, `<key>_d<n>.json` holds the rig: nodes, rams, markers, collider boxes, track belts and numbers.
The `mats` array in it has the exact colours above, per machine. `<key>_d<n>.bytes` holds the gzipped meshes.
Both are made by the fleet viewer's `tools/unity_export.js`.
