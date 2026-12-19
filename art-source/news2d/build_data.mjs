// 게임 대본(GameData.cs)에서 뉴스 문구를 읽어 data.js 를 만든다. 문구를 손으로 옮겨 적지 않는다.
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
const here = path.dirname(fileURLToPath(import.meta.url));
const src = fs.readFileSync(path.resolve(here, "../../GameJam/Assets/Scripts/GameData.cs"), "utf8");
const str = (name) => { const m = src.match(new RegExp(`const string ${name} = "((?:[^"\\\\]|\\\\.)*)"`)); if (!m) throw new Error(name + " 을 찾지 못했다"); return JSON.parse('"' + m[1] + '"'); };
const arr = (name) => { const m = src.match(new RegExp(`string\\[\\] ${name} =\\s*\\{([\\s\\S]*?)\\};`)); if (!m) throw new Error(name + " 을 찾지 못했다"); const out = [...m[1].matchAll(/"((?:[^"\\]|\\.)*)"/g)].map((x) => JSON.parse('"' + x[1] + '"')); if (out.length !== 4) throw new Error(name + " 줄 수가 4가 아니다: " + out.length); return out; };
const data = { label: str("NewsLabel"), channel: str("NewsChannel"), anon: str("NewsAnonymous"), start: arr("NewsStart"), yes: arr("NewsYes"), no: arr("NewsNo") };
fs.writeFileSync(path.join(here, "data.js"), "window.NEWS = " + JSON.stringify(data, null, 1) + ";\n");
console.log(JSON.stringify(data, null, 1));
