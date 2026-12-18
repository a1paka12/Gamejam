# Rail track
- Source: "Railway Track, Straight", tevy, v1 LOD0, CC0 1.0: https://tevy.dev/models/rail-track-straight
- License: https://creativecommons.org/publicdomain/zero/1.0/
- `RailTrack_Straight.obj` is the original 10 m piece, decompressed. It starts at the origin and runs along +Z.
- `RailTrack_BranchCurve.obj` is the same piece bent to a 20 m radius (28.6 degrees over 10 m, turning right) for the side track.
- Textures are the originals converted from KTX2 to PNG. `_MetallicSmoothness` packs metalness (RGB) and inverted roughness (A) for URP Lit.
- Conversion scripts: `art-source/rail-track/`. Materials and `TrolleyRailway.prefab` are made by `Assets/B4Environment/Editor/B4SourcedProps.cs`.
