const fs = require('fs'); const path = require('path'); const { PNG } = require('pngjs');
const BASIS = require('./basis_transcoder.cjs');
const dir = process.argv[2];
BASIS({ wasmBinary: fs.readFileSync(path.join(__dirname, 'basis_transcoder.wasm')) }).then((basis) => {
  basis.initializeBasis();
  for (const f of fs.readdirSync(dir).filter((n) => n.endsWith('.ktx2'))) {
    const file = new basis.KTX2File(new Uint8Array(fs.readFileSync(path.join(dir, f))));
    if (!file.isValid()) throw new Error('invalid ktx2 ' + f);
    const w = file.getWidth(), h = file.getHeight();
    if (!file.startTranscoding()) throw new Error('startTranscoding failed ' + f);
    const RGBA32 = 13;
    const dst = new Uint8Array(file.getImageTranscodedSizeInBytes(0, 0, 0, RGBA32));
    if (!file.transcodeImage(dst, 0, 0, 0, RGBA32, 0, -1, -1)) throw new Error('transcode failed ' + f);
    const st = [0,1,2,3].map((c) => { let mn=255,mx=0,s=0; for (let i=c;i<dst.length;i+=4){const v=dst[i]; if(v<mn)mn=v; if(v>mx)mx=v; s+=v;} return `${mn}-${mx}~${Math.round(s/(dst.length/4))}`; });
    const png = new PNG({ width: w, height: h }); png.data = Buffer.from(dst);
    fs.writeFileSync(path.join(dir, f.replace('.ktx2', '.png')), PNG.sync.write(png));
    console.log(f, w + 'x' + h, 'uastc', file.isUASTC(), 'hasAlpha', file.getHasAlpha(), 'levels', file.getLevels(), 'RGBA min-max~mean', st.join(' '));
    file.close(); file.delete();
  }
});
