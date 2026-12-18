import { NodeIO } from '@gltf-transform/core';
import { EXTMeshoptCompression, KHRMeshQuantization, KHRTextureBasisu } from '@gltf-transform/extensions';
import { MeshoptDecoder } from 'meshoptimizer';
import { createRequire } from 'module';
import fs from 'fs';
const require = createRequire(import.meta.url);
const { PNG } = require('pngjs');

const [,, input, outDir] = process.argv;
fs.mkdirSync(outDir, { recursive: true });
await MeshoptDecoder.ready;
const io = new NodeIO().registerExtensions([EXTMeshoptCompression, KHRMeshQuantization, KHRTextureBasisu]).registerDependencies({ 'meshopt.decoder': MeshoptDecoder });
const doc = await io.read(input);

// ---- geometry
const prims = [];
for (const node of doc.getRoot().listNodes()) {
  const mesh = node.getMesh(); if (!mesh) continue;
  const m = node.getWorldMatrix();
  const tp = (v) => [m[0]*v[0]+m[4]*v[1]+m[8]*v[2]+m[12], m[1]*v[0]+m[5]*v[1]+m[9]*v[2]+m[13], m[2]*v[0]+m[6]*v[1]+m[10]*v[2]+m[14]];
  const tn = (v) => { const x=m[0]*v[0]+m[4]*v[1]+m[8]*v[2], y=m[1]*v[0]+m[5]*v[1]+m[9]*v[2], z=m[2]*v[0]+m[6]*v[1]+m[10]*v[2]; const l=Math.hypot(x,y,z)||1; return [x/l,y/l,z/l]; };
  for (const p of mesh.listPrimitives()) {
    const pos = p.getAttribute('POSITION'), nor = p.getAttribute('NORMAL'), uv = p.getAttribute('TEXCOORD_0'), idx = p.getIndices();
    const P=[],N=[],U=[],I=[];
    for (let i=0;i<pos.getCount();i++){ P.push(tp(pos.getElement(i,[]))); N.push(tn(nor.getElement(i,[]))); U.push(uv.getElement(i,[])); }
    if (idx) for (let i=0;i<idx.getCount();i++) I.push(idx.getScalar(i)); else for (let i=0;i<pos.getCount();i++) I.push(i);
    const mat = p.getMaterial();
    prims.push({ material: mat.getName(), mode: p.getMode(), positions:P, normals:N, uvs:U, indices:I });
    const ax = (k)=>[Math.min(...P.map(v=>v[k])).toFixed(3), Math.max(...P.map(v=>v[k])).toFixed(3)];
    const zs = [...new Set(P.map(v=>v[2].toFixed(2)))].map(Number).sort((a,b)=>a-b);
    const us = [Math.min(...U.map(v=>v[0])).toFixed(2), Math.max(...U.map(v=>v[0])).toFixed(2), Math.min(...U.map(v=>v[1])).toFixed(2), Math.max(...U.map(v=>v[1])).toFixed(2)];
    console.log(mat.getName(), 'mode', p.getMode(), 'verts', P.length, 'tris', I.length/3, 'x', ax(0), 'y', ax(1), 'z', ax(2), 'uv', us, 'distinct z', zs.length, zs.length<=40?zs.join(' '):zs.slice(0,25).join(' ')+' ...');
  }
}
fs.writeFileSync(outDir + '/mesh.json', JSON.stringify(prims));

// ---- textures: raw KTX2 out, transcoded by textures.cjs
for (const tex of doc.getRoot().listTextures()) fs.writeFileSync(`${outDir}/${tex.getName()}.ktx2`, Buffer.from(tex.getImage()));
for (const mat of doc.getRoot().listMaterials()) console.log('material', mat.getName(), 'base', mat.getBaseColorFactor(), 'metal', mat.getMetallicFactor(), 'rough', mat.getRoughnessFactor(), 'normalScale', mat.getNormalScale(), 'occl', !!mat.getOcclusionTexture(), 'doubleSided', mat.getDoubleSided());
