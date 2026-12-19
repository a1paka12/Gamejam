#!/usr/bin/env python3
"""컷 목록(JSON)으로 demo.mp4를 만든다.

    python3 edit.py cuts.json [-o demo.mp4] [--keep-temp] [--preset medium]

cuts.json은 목록 하나이거나, 설정이 붙은 객체다(cuts.example.json 참고).
  목록 칸
    컷:   {"src": "full.mp4", "in": 12.4, "out": 16.0, "fade": 0.25, "transition": "cross", "volume": 1.0}
    카드: {"card": ["줄1", "줄2"], "dur": 2.0, "fade": 0.4, "size": 64, "color": "#e8e8e8"}
  "fade"는 그 칸과 다음 칸 사이 전환 길이(초). 0이면 바로 붙인다.
  "transition": "cross"(교차 페이드, 컷 기본) 또는 "black"(암전을 거침, 카드 앞뒤 기본).
  객체 설정(모두 선택)
    "items"(또는 "cuts"): 위 목록
    "output": 출력 파일(기본 cuts.json 옆 demo.mp4)
    "default_fade": 컷에 fade가 없을 때(기본 0.25)
    "fade_in", "fade_out": 영상 전체 처음·끝 암전(초, 소리도 같이)
    "game_volume": 게임 소리 크기(기본 1.0)
    "music": {"src": "bgm.wav", "volume": 0.5, "start": 0.0, "fade_in": 1.0, "fade_out": 2.0, "loop": true}
    "card_size": 카드 글자 크기(px, 기본 64. 글꼴이 16단위 픽셀 글꼴이라 16의 배수가 또렷하다)
경로는 cuts.json이 있는 폴더 기준.
컷마다 소리 앞뒤에 12ms 페이드를 넣어 딸깍 소리를 없앤다. 출력: 1920x1080, 30fps, H.264 yuv420p crf 18, AAC 192k.
카드 글꼴은 GameJam/Assets/Resources/Fonts/NeoDunggeunmoPro-Regular.ttf(이 ffmpeg에는 drawtext가 없어 직접 그린다).
"""
import argparse
import json
import math
import os
import shutil
import struct
import subprocess
import sys
import tempfile

W, H, FPS = 1920, 1080, 30
CLICK_FADE = 0.012
HERE = os.path.dirname(os.path.abspath(__file__))
FONT = os.path.normpath(os.path.join(HERE, "..", "..", "GameJam", "Assets", "Resources", "Fonts", "NeoDunggeunmoPro-Regular.ttf"))


def run(cmd):
    p = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
    if p.returncode != 0:
        sys.stderr.write("명령 실패: " + " ".join(cmd) + "\n" + p.stderr[-3000:] + "\n")
        raise SystemExit(1)
    return p.stdout


def has_audio(path):
    out = run(["ffprobe", "-v", "error", "-select_streams", "a", "-show_entries", "stream=index", "-of", "csv=p=0", path])
    return bool(out.strip())


# ---------- TrueType(glyf) 글꼴 그리기: 표준 라이브러리만 ----------
class TTFont:
    def __init__(self, path):
        with open(path, "rb") as f:
            self.d = d = f.read()
        n = struct.unpack(">H", d[4:6])[0]
        self.t = {}
        for i in range(n):
            tag, _, off, ln = struct.unpack(">4sIII", d[12 + 16 * i:28 + 16 * i])
            self.t[tag.decode("latin-1")] = (off, ln)
        h = self.t["head"][0]
        self.upem = struct.unpack(">H", d[h + 18:h + 20])[0]
        locfmt = struct.unpack(">h", d[h + 50:h + 52])[0]
        hh = self.t["hhea"][0]
        self.ascent, self.descent = struct.unpack(">hh", d[hh + 4:hh + 8])
        nhm = struct.unpack(">H", d[hh + 34:hh + 36])[0]
        mp = self.t["maxp"][0]
        self.nglyphs = struct.unpack(">H", d[mp + 4:mp + 6])[0]
        lo = self.t["loca"][0]
        if locfmt == 0:
            self.loca = [struct.unpack(">H", d[lo + 2 * i:lo + 2 * i + 2])[0] * 2 for i in range(self.nglyphs + 1)]
        else:
            self.loca = list(struct.unpack(">%dI" % (self.nglyphs + 1), d[lo:lo + 4 * (self.nglyphs + 1)]))
        hm = self.t["hmtx"][0]
        adv = [struct.unpack(">H", d[hm + 4 * i:hm + 4 * i + 2])[0] for i in range(nhm)]
        self.adv = adv + [adv[-1]] * (self.nglyphs - nhm)
        self.cmap = self._cmap()

    def _cmap(self):
        d = self.d
        base = self.t["cmap"][0]
        n = struct.unpack(">H", d[base + 2:base + 4])[0]
        best = None
        for i in range(n):
            pid, eid, off = struct.unpack(">HHI", d[base + 4 + 8 * i:base + 12 + 8 * i])
            fmt = struct.unpack(">H", d[base + off:base + off + 2])[0]
            if fmt == 12 and (best is None or best[0] != 12):
                best = (12, base + off)
            elif fmt == 4 and best is None and (pid == 3 or pid == 0):
                best = (4, base + off)
        m = {}
        if best is None:
            return m
        fmt, o = best
        if fmt == 4:
            segx2 = struct.unpack(">H", d[o + 6:o + 8])[0]
            seg = segx2 // 2
            ends = struct.unpack(">%dH" % seg, d[o + 14:o + 14 + segx2])
            starts = struct.unpack(">%dH" % seg, d[o + 16 + segx2:o + 16 + 2 * segx2])
            deltas = struct.unpack(">%dh" % seg, d[o + 16 + 2 * segx2:o + 16 + 3 * segx2])
            ro_base = o + 16 + 3 * segx2
            ros = struct.unpack(">%dH" % seg, d[ro_base:ro_base + segx2])
            for s in range(seg):
                for c in range(starts[s], ends[s] + 1):
                    if c == 0xFFFF:
                        continue
                    if ros[s] == 0:
                        g = (c + deltas[s]) & 0xFFFF
                    else:
                        a = ro_base + 2 * s + ros[s] + 2 * (c - starts[s])
                        g = struct.unpack(">H", d[a:a + 2])[0]
                        if g:
                            g = (g + deltas[s]) & 0xFFFF
                    m[c] = g
        else:
            ng = struct.unpack(">I", d[o + 12:o + 16])[0]
            for i in range(ng):
                sc, ec, sg = struct.unpack(">III", d[o + 16 + 12 * i:o + 28 + 12 * i])
                for c in range(sc, ec + 1):
                    m[c] = sg + c - sc
        return m

    def glyph(self, ch):
        return self.cmap.get(ord(ch), 0)

    def contours(self, gid, depth=0):
        """[(x, y, on), ...] 윤곽 목록(글꼴 단위, y 위로)."""
        d = self.d
        g0 = self.t["glyf"][0] + self.loca[gid]
        if self.loca[gid + 1] <= self.loca[gid] or depth > 8:
            return []
        nc = struct.unpack(">h", d[g0:g0 + 2])[0]
        p = g0 + 10
        if nc >= 0:
            ends = struct.unpack(">%dH" % nc, d[p:p + 2 * nc])
            p += 2 * nc
            ilen = struct.unpack(">H", d[p:p + 2])[0]
            p += 2 + ilen
            npts = ends[-1] + 1 if nc else 0
            flags = []
            while len(flags) < npts:
                f = d[p]
                p += 1
                flags.append(f)
                if f & 8:
                    r = d[p]
                    p += 1
                    flags.extend([f] * r)
            flags = flags[:npts]
            xs, ys = [], []
            v = 0
            for f in flags:
                if f & 2:
                    dv = d[p]
                    p += 1
                    v += dv if f & 16 else -dv
                elif not f & 16:
                    v += struct.unpack(">h", d[p:p + 2])[0]
                    p += 2
                xs.append(v)
            v = 0
            for f in flags:
                if f & 4:
                    dv = d[p]
                    p += 1
                    v += dv if f & 32 else -dv
                elif not f & 32:
                    v += struct.unpack(">h", d[p:p + 2])[0]
                    p += 2
                ys.append(v)
            out, s = [], 0
            for e in ends:
                out.append([(xs[i], ys[i], bool(flags[i] & 1)) for i in range(s, e + 1)])
                s = e + 1
            return out
        out = []
        while True:
            fl, gi = struct.unpack(">HH", d[p:p + 4])
            p += 4
            if fl & 1:
                a1, a2 = struct.unpack(">hh", d[p:p + 4])
                p += 4
            else:
                a1, a2 = struct.unpack(">bb", d[p:p + 2])
                p += 2
            dx, dy = (a1, a2) if fl & 2 else (0, 0)
            xx, xy, yx, yy = 1.0, 0.0, 0.0, 1.0
            if fl & 8:
                xx = yy = struct.unpack(">h", d[p:p + 2])[0] / 16384.0
                p += 2
            elif fl & 0x40:
                xx, yy = [v / 16384.0 for v in struct.unpack(">hh", d[p:p + 4])]
                p += 4
            elif fl & 0x80:
                xx, xy, yx, yy = [v / 16384.0 for v in struct.unpack(">hhhh", d[p:p + 8])]
                p += 8
            for c in self.contours(gi, depth + 1):
                out.append([(x * xx + y * yx + dx, x * xy + y * yy + dy, on) for x, y, on in c])
            if not fl & 0x20:
                break
        return out


def flatten(contour):
    """on/off 점(2차 곡선)을 꺾은선으로."""
    pts = contour
    n = len(pts)
    if n == 0:
        return []
    start = next((i for i in range(n) if pts[i][2]), None)
    if start is None:  # 모두 곡선 점: 첫 두 점의 가운데에서 시작
        a, b = pts[0], pts[1 % n]
        pts = [((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, True)] + pts
        n = len(pts)
        start = 0
    seq = pts[start:] + pts[:start] + [pts[start]]
    out = [(seq[0][0], seq[0][1])]
    i = 1
    while i < len(seq):
        x, y, on = seq[i]
        if on:
            out.append((x, y))
            i += 1
            continue
        nx, ny, non = seq[i + 1] if i + 1 < len(seq) else seq[0]
        if not non:
            nx, ny = (x + nx) / 2, (y + ny) / 2
        px, py = out[-1]
        for k in range(1, 9):
            t = k / 8
            out.append(((1 - t) ** 2 * px + 2 * (1 - t) * t * x + t * t * nx, (1 - t) ** 2 * py + 2 * (1 - t) * t * y + t * t * ny))
        i += 1 if not non else 2
    return out


def render_line(font, text, size, ss=4):
    """글 한 줄 → (너비, 높이, 덮인 정도 bytearray 0..255)."""
    s = size / font.upem
    edges = []
    pen = 0.0
    asc = font.ascent * s
    for ch in text:
        g = font.glyph(ch)
        for c in font.contours(g):
            poly = flatten(c)
            for (x0, y0), (x1, y1) in zip(poly, poly[1:]):
                X0, Y0 = pen + x0 * s, asc - y0 * s
                X1, Y1 = pen + x1 * s, asc - y1 * s
                if Y0 != Y1:
                    edges.append((X0, Y0, X1, Y1))
        pen += font.adv[g] * s
    w = max(1, int(math.ceil(pen)))
    h = max(1, int(math.ceil((font.ascent - font.descent) * s)))
    acc = [0.0] * (w * h)
    for row in range(h):
        for k in range(ss):
            y = row + (k + 0.5) / ss
            xs = []
            for x0, y0, x1, y1 in edges:
                if (y0 <= y < y1) or (y1 <= y < y0):
                    xs.append((x0 + (y - y0) * (x1 - x0) / (y1 - y0), 1 if y1 > y0 else -1))
            if not xs:
                continue
            xs.sort()
            wind = 0
            for j in range(len(xs) - 1):
                wind += xs[j][1]
                if wind == 0:
                    continue
                a, b = max(0.0, xs[j][0]), min(float(w), xs[j + 1][0])
                if b <= a:
                    continue
                pa, pb = int(a), int(math.ceil(b))
                base = row * w
                for px in range(pa, pb):
                    ov = min(b, px + 1) - max(a, px)
                    if ov > 0:
                        acc[base + px] += ov / ss
    cov = bytearray(min(255, int(v * 255 + 0.5)) for v in acc)
    return w, h, cov


def hex_rgb(s):
    s = (s or "#e8e8e8").lstrip("#")
    return tuple(int(s[i:i + 2], 16) for i in (0, 2, 4))


def make_card_ppm(lines, path, size=64, color="#e8e8e8", font_path=FONT):
    font = TTFont(font_path)
    rgb = hex_rgb(color)
    rendered = [render_line(font, ln, size) for ln in lines]
    gap = int(size * 0.5)
    total_h = sum(r[1] for r in rendered) + gap * (len(rendered) - 1)
    img = bytearray(W * H * 3)
    y = (H - total_h) // 2
    for w, h, cov in rendered:
        x0 = (W - w) // 2
        for ry in range(h):
            yy = y + ry
            if not 0 <= yy < H:
                continue
            for rx in range(w):
                c = cov[ry * w + rx]
                if not c:
                    continue
                xx = x0 + rx
                if not 0 <= xx < W:
                    continue
                o = (yy * W + xx) * 3
                img[o] = rgb[0] * c // 255
                img[o + 1] = rgb[1] * c // 255
                img[o + 2] = rgb[2] * c // 255
        y += h + gap
    with open(path, "wb") as f:
        f.write(b"P6\n%d %d\n255\n" % (W, H))
        f.write(img)


# ---------- 칸 → 중간 파일 ----------
VNORM = ("fps=%d,scale=%d:%d:force_original_aspect_ratio=decrease,pad=%d:%d:(ow-iw)/2:(oh-ih)/2,"
         "setsar=1,format=yuv420p" % (FPS, W, H, W, H))
ANORM = "aresample=48000,aformat=sample_fmts=fltp:channel_layouts=stereo"


def frames_of(sec):
    return max(1, int(round(sec * FPS)))


def make_clip(item, base, out, preset):
    src = item["src"]
    if not os.path.isabs(src):
        src = os.path.join(base, src)
    t_in = float(item.get("in", 0.0))
    t_out = float(item["out"])
    n = frames_of(t_out - t_in)
    dur = n / FPS
    vol = float(item.get("volume", 1.0))
    cmd = ["ffmpeg", "-y", "-hide_banner", "-loglevel", "error", "-ss", "%.4f" % t_in, "-t", "%.4f" % (dur + 0.2), "-i", src]
    if has_audio(src):
        ain = "[0:a]"
    else:
        cmd += ["-f", "lavfi", "-i", "anullsrc=r=48000:cl=stereo"]
        ain = "[1:a]"
    fc = ("[0:v]%s,trim=end_frame=%d,setpts=PTS-STARTPTS[v];"
          "%s%s,apad,atrim=0:%.6f,asetpts=N/SR/TB,afade=t=in:d=%.3f,afade=t=out:st=%.6f:d=%.3f,volume=%.3f[a]"
          % (VNORM, n, ain, ANORM, dur, CLICK_FADE, dur - CLICK_FADE, CLICK_FADE, vol))
    cmd += ["-filter_complex", fc, "-map", "[v]", "-map", "[a]", "-frames:v", str(n), "-r", str(FPS),
            "-c:v", "libx264", "-preset", preset, "-crf", "10", "-pix_fmt", "yuv420p", "-c:a", "pcm_s16le", out]
    run(cmd)
    return dur


def make_card(item, tmp, out, preset, default_size):
    lines = item["card"] if isinstance(item["card"], list) else [str(item["card"])]
    dur = frames_of(float(item.get("dur", 2.0))) / FPS
    ppm = out + ".ppm"
    make_card_ppm(lines, ppm, int(item.get("size", default_size)), item.get("color", "#e8e8e8"))
    tf = min(0.35, dur / 4)  # 글자가 검은 바탕에서 밝아지고 어두워진다
    n = frames_of(dur)
    fc = ("[0:v]%s,trim=end_frame=%d,setpts=PTS-STARTPTS,fade=t=in:st=0:d=%.3f,fade=t=out:st=%.6f:d=%.3f[v];"
          "[1:a]%s,atrim=0:%.6f,asetpts=N/SR/TB[a]" % (VNORM, n, tf, dur - tf, tf, ANORM, dur))
    run(["ffmpeg", "-y", "-hide_banner", "-loglevel", "error", "-loop", "1", "-framerate", str(FPS), "-i", ppm,
         "-f", "lavfi", "-i", "anullsrc=r=48000:cl=stereo", "-filter_complex", fc, "-map", "[v]", "-map", "[a]",
         "-frames:v", str(n), "-r", str(FPS), "-c:v", "libx264", "-preset", preset, "-crf", "10", "-pix_fmt", "yuv420p",
         "-c:a", "pcm_s16le", out])
    return dur


# ---------- 이어 붙이기 ----------
def build(cfg_path, out=None, keep=False, preset="medium"):
    cfg_path = os.path.abspath(cfg_path)
    base = os.path.dirname(cfg_path)
    with open(cfg_path, encoding="utf-8") as f:
        cfg = json.load(f)
    if isinstance(cfg, list):
        cfg = {"items": cfg}
    items = cfg.get("items") or cfg.get("cuts") or []
    if not items:
        raise SystemExit("컷 목록이 비었습니다.")
    out = out or cfg.get("output") or "demo.mp4"
    if not os.path.isabs(out):
        out = os.path.join(base, out)
    default_fade = float(cfg.get("default_fade", 0.25))
    card_size = int(cfg.get("card_size", 64))

    tmp = tempfile.mkdtemp(prefix="demo_edit_")
    try:
        segs = []  # (경로, 길이, 다음 칸과 전환 길이, 전환 종류)
        for i, it in enumerate(items):
            p = os.path.join(tmp, "seg_%03d.mkv" % i)
            if "card" in it:
                dur = make_card(it, tmp, p, "veryfast", card_size)
                fade = float(it.get("fade", 0.4))
                kind = it.get("transition", "black")
            else:
                dur = make_clip(it, base, p, "veryfast")
                fade = float(it.get("fade", default_fade))
                kind = it.get("transition", "cross")
            # 다음 칸이 카드면 암전을 거친다
            if i + 1 < len(items) and "card" in items[i + 1] and "transition" not in it:
                kind = "black"
            segs.append([p, dur, fade, kind])
            print("칸 %d: %s %.2f초" % (i, "카드" if "card" in it else os.path.basename(str(it.get("src"))), dur))

        inputs = []
        for p, _, _, _ in segs:
            inputs += ["-i", p]
        parts = []
        for i in range(len(segs)):
            parts.append("[%d:v]settb=AVTB,setpts=PTS-STARTPTS,fps=%d,format=yuv420p[v%d]" % (i, FPS, i))
            parts.append("[%d:a]%s,asetpts=PTS-STARTPTS[a%d]" % (i, ANORM, i))
        cur_v, cur_a = "v0", "a0"
        length = segs[0][1]
        for i in range(1, len(segs)):
            prev = segs[i - 1]
            d = min(prev[2], prev[1] / 2, segs[i][1] / 2)
            d = math.floor(d * FPS) / FPS
            nv, na = "x%d" % i, "y%d" % i
            if d > 0:
                trans = "fadeblack" if prev[3] == "black" else "fade"
                parts.append("[%s][v%d]xfade=transition=%s:duration=%.6f:offset=%.6f[%s]" % (cur_v, i, trans, d, length - d, nv))
                parts.append("[%s][a%d]acrossfade=d=%.6f:c1=tri:c2=tri[%s]" % (cur_a, i, d, na))
                length += segs[i][1] - d
            else:
                parts.append("[%s][%s][v%d][a%d]concat=n=2:v=1:a=1[%s][%s]" % (cur_v, cur_a, i, i, nv, na))
                length += segs[i][1]
            cur_v, cur_a = nv, na

        fi, fo = float(cfg.get("fade_in", 0.0)), float(cfg.get("fade_out", 0.0))
        vchain, achain = [], ["volume=%.3f" % float(cfg.get("game_volume", 1.0))]
        if fi > 0:
            vchain.append("fade=t=in:st=0:d=%.3f" % fi)
            achain.append("afade=t=in:st=0:d=%.3f" % fi)
        if fo > 0:
            vchain.append("fade=t=out:st=%.6f:d=%.3f" % (max(0.0, length - fo), fo))
            achain.append("afade=t=out:st=%.6f:d=%.3f" % (max(0.0, length - fo), fo))
        parts.append("[%s]%s[vout]" % (cur_v, ",".join(vchain) if vchain else "null"))
        parts.append("[%s]%s,atrim=0:%.6f[game]" % (cur_a, ",".join(achain), length))

        music = cfg.get("music")
        if music and music.get("src"):
            mp = music["src"] if os.path.isabs(music["src"]) else os.path.join(base, music["src"])
            if music.get("loop", True):
                inputs += ["-stream_loop", "-1"]
            inputs += ["-i", mp]
            mi = len(segs)
            mchain = [ANORM, "atrim=start=%.6f" % float(music.get("start", 0.0)), "asetpts=PTS-STARTPTS",
                      "apad", "atrim=0:%.6f" % length, "volume=%.3f" % float(music.get("volume", 0.5))]
            mfi, mfo = float(music.get("fade_in", 1.0)), float(music.get("fade_out", 2.0))
            if mfi > 0:
                mchain.append("afade=t=in:st=0:d=%.3f" % mfi)
            if mfo > 0:
                mchain.append("afade=t=out:st=%.6f:d=%.3f" % (max(0.0, length - mfo), mfo))
            parts.append("[%d:a]%s[music]" % (mi, ",".join(mchain)))
            parts.append("[game][music]amix=inputs=2:normalize=0:duration=first[aout]")
        else:
            parts.append("[game]anull[aout]")

        cmd = ["ffmpeg", "-y", "-hide_banner", "-loglevel", "error"] + inputs + [
            "-filter_complex", ";".join(parts), "-map", "[vout]", "-map", "[aout]",
            "-t", "%.6f" % length, "-r", str(FPS),
            "-c:v", "libx264", "-preset", preset, "-crf", "18", "-pix_fmt", "yuv420p",
            "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709", "-color_range", "tv",
            "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-ac", "2", "-movflags", "+faststart", out]
        run(cmd)
        print("만듦: %s (%.2f초, 칸 %d개)" % (out, length, len(segs)))
        return out, length
    finally:
        if keep:
            print("중간 파일:", tmp)
        else:
            shutil.rmtree(tmp, ignore_errors=True)


def main():
    ap = argparse.ArgumentParser(description="컷 목록 → demo.mp4")
    ap.add_argument("cuts")
    ap.add_argument("-o", "--out")
    ap.add_argument("--keep-temp", action="store_true")
    ap.add_argument("--preset", default="medium")
    a = ap.parse_args()
    build(a.cuts, a.out, a.keep_temp, a.preset)


if __name__ == "__main__":
    main()
