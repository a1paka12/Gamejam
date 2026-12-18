# Rail track conversion

Turns tevy.dev's CC0 "Railway Track, Straight" GLB into the files in `GameJam/Assets/B4Environment/Sourced/RailTrack/`.

```
npm install @gltf-transform/core @gltf-transform/extensions meshoptimizer three pngjs
cp node_modules/three/examples/jsm/libs/basis/basis_transcoder.js basis_transcoder.cjs
cp node_modules/three/examples/jsm/libs/basis/basis_transcoder.wasm .
curl -o straight.glb https://tevy.dev/models/rail-track-straight/v1/lod0.glb
node decode.mjs straight.glb decoded     # meshopt geometry -> mesh.json, textures -> .ktx2
node textures.cjs decoded                # .ktx2 -> .png
node build.mjs decoded unity_out         # OBJ pieces and URP textures
```

`build.mjs` writes the straight piece unchanged and a copy bent to a 20 m radius for the side track (`RADIUS`, `LENGTH` at the top).
