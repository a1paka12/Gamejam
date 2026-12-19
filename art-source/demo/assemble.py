#!/usr/bin/env python3
"""데모 녹화 폴더(Logs/DemoRec/<시각>/)를 full.mp4로 묶는다.

    python3 assemble.py <녹화 폴더> [--fps 30] [--crf 18] [--preset medium] [--audio-shift 0.0]
    python3 assemble.py --selftest [--dir 작업폴더]

입력: frames/f000000.jpg…, frames.csv(index,time,tag), audio.wav, meta.json(audio_offset_sec)
출력(같은 폴더):
    full.mp4      1920x1080, 30fps 고정, H.264 yuv420p crf 18, AAC 192k
    segments.txt  tag 구간별 시작·끝 시각(full.mp4 기준, 컷 고를 때 쓴다)
    frames_concat.txt  ffmpeg concat 목록(프레임마다 실제 간격을 duration으로 적음)

영상 시각 0 = 첫 프레임. 소리는 meta.json의 audio_offset_sec(첫 프레임 기준 소리 시작 시각)만큼 밀거나 자른다.
--audio-shift로 더 밀 수 있다(+면 소리를 늦춤).
"""
import argparse
import csv
import json
import math
import os
import random
import shutil
import subprocess
import sys
import tempfile

W, H = 1920, 1080


def run(cmd, quiet=True):
    p = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
    if p.returncode != 0:
        sys.stderr.write("명령 실패: " + " ".join(cmd) + "\n" + p.stderr[-3000:] + "\n")
        raise SystemExit(1)
    if not quiet and p.stderr:
        sys.stderr.write(p.stderr)
    return p.stdout


def probe(path):
    out = run(["ffprobe", "-v", "error", "-show_streams", "-show_format", "-of", "json", path])
    return json.loads(out)


def read_rows(folder):
    rows = []
    with open(os.path.join(folder, "frames.csv"), newline="", encoding="utf-8") as f:
        for r in csv.DictReader(f):
            try:
                rows.append((int(r["index"]), float(r["time"]), (r.get("tag") or "").strip()))
            except (KeyError, ValueError):
                continue
    rows.sort(key=lambda x: x[1])
    return rows


def fmt_t(t):
    m = int(t // 60)
    return "%d:%05.2f" % (m, t - 60 * m)


def write_segments(path, rows, t0, total, meta, kept, missing):
    groups = []
    for _, t, tag in rows:
        if groups and groups[-1][0] == tag:
            continue
        groups.append([tag, t - t0])
    lines = []
    lines.append("# full.mp4 기준 시각(초). 길이 %.2f초, 프레임 %d장(없는 파일 %d장), 평균 %.1ffps" %
                 (total, kept, missing, kept / total if total > 0 else 0))
    if meta:
        lines.append("# 녹화: %sx%s, 건너뛴 캡처 %s, 소리 오프셋 %s초, 멈춘 까닭: %s" % (
            meta.get("width"), meta.get("height"), meta.get("frames_dropped"),
            meta.get("audio_offset_sec"), meta.get("stop_reason")))
    lines.append("# 시작      끝        길이     tag            (분:초)")
    for i, (tag, start) in enumerate(groups):
        end = groups[i + 1][1] if i + 1 < len(groups) else total
        start = max(0.0, start)
        lines.append("%8.2f  %8.2f  %7.2f   %-14s (%s ~ %s)" % (start, end, end - start, tag or "-", fmt_t(start), fmt_t(end)))
    with open(path, "w", encoding="utf-8") as f:
        f.write("\n".join(lines) + "\n")


def assemble(folder, fps=30, crf=18, preset="medium", audio_shift=0.0, out_name="full.mp4"):
    folder = os.path.abspath(folder)
    meta = {}
    mp = os.path.join(folder, "meta.json")
    if os.path.exists(mp):
        with open(mp, encoding="utf-8") as f:
            meta = json.load(f)
    rows = read_rows(folder)
    if not rows:
        raise SystemExit("frames.csv에 프레임이 없습니다: " + folder)

    kept_rows = []
    missing = 0
    for idx, t, tag in rows:
        rel = os.path.join("frames", "f%06d.jpg" % idx)
        if os.path.exists(os.path.join(folder, rel)):
            kept_rows.append((idx, t, tag, rel))
        else:
            missing += 1
    if not kept_rows:
        raise SystemExit("frames/ 안에 csv에 적힌 JPG가 하나도 없습니다.")
    if missing:
        print("경고: csv에 있으나 파일이 없는 프레임 %d장(건너뜀)" % missing)

    t0 = kept_rows[0][1]
    step = 1.0 / fps
    total = kept_rows[-1][1] - t0 + step
    total = round(total * fps) / fps  # 프레임 경계에 맞춘다

    # concat 목록: 프레임마다 다음 프레임까지의 실제 간격. 마지막 파일은 한 번 더 적어야 duration이 먹는다.
    concat = os.path.join(folder, "frames_concat.txt")
    with open(concat, "w", encoding="utf-8") as f:
        f.write("ffconcat version 1.0\n")
        for i, (_, t, _, rel) in enumerate(kept_rows):
            nxt = kept_rows[i + 1][1] if i + 1 < len(kept_rows) else t + step
            f.write("file '%s'\nduration %.6f\n" % (rel.replace("'", "'\\''"), max(0.001, nxt - t)))
        f.write("file '%s'\n" % kept_rows[-1][3].replace("'", "'\\''"))

    wav = os.path.join(folder, "audio.wav")
    has_audio = os.path.exists(wav) and os.path.getsize(wav) > 44
    offset = float(meta.get("audio_offset_sec") or 0.0) + audio_shift

    vf = ("[0:v]fps=%d,scale=%d:%d:force_original_aspect_ratio=decrease:out_color_matrix=bt709:out_range=tv,"
          "pad=%d:%d:(ow-iw)/2:(oh-ih)/2,setsar=1,format=yuv420p[v]" % (fps, W, H, W, H))
    if has_audio:
        if offset >= 0:
            shift = "adelay=delays=%d:all=1" % int(round(offset * 1000))
        else:
            shift = "atrim=start=%.6f,asetpts=PTS-STARTPTS" % (-offset)
        af = "[1:a]aresample=48000,aformat=sample_fmts=fltp:channel_layouts=stereo,%s,apad,atrim=0:%.6f,asetpts=N/SR/TB[a]" % (shift, total)
        ain = ["-i", wav]
    else:
        af = "[1:a]atrim=0:%.6f[a]" % total
        ain = ["-f", "lavfi", "-i", "anullsrc=r=48000:cl=stereo"]
        print("경고: audio.wav가 없거나 비었습니다. 무음으로 만듭니다.")

    out = os.path.join(folder, out_name)
    cmd = ["ffmpeg", "-y", "-hide_banner", "-loglevel", "error",
           "-f", "concat", "-safe", "0", "-i", concat] + ain + [
        "-filter_complex", vf + ";" + af, "-map", "[v]", "-map", "[a]",
        "-t", "%.6f" % total, "-r", str(fps),
        "-c:v", "libx264", "-preset", preset, "-crf", str(crf), "-pix_fmt", "yuv420p",
        "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709", "-color_range", "tv",
        "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-ac", "2",
        "-movflags", "+faststart", out]
    print("인코딩: %d장, %.2f초, 소리 %s(오프셋 %+.3f초) → %s" % (len(kept_rows), total, "있음" if has_audio else "없음", offset, out))
    run(cmd)

    write_segments(os.path.join(folder, "segments.txt"), rows, t0, total, meta, len(kept_rows), missing)

    info = probe(out)
    v = next(s for s in info["streams"] if s["codec_type"] == "video")
    a = next((s for s in info["streams"] if s["codec_type"] == "audio"), None)
    dur = float(info["format"]["duration"])
    print("결과: %sx%s %s fps(평균 %s), %s 프레임, %.3f초, 소리 %s" % (
        v["width"], v["height"], v["r_frame_rate"], v["avg_frame_rate"], v.get("nb_frames"), dur,
        ("%s %sHz %sch" % (a["codec_name"], a["sample_rate"], a["channels"])) if a else "없음"))
    if meta.get("audio_duration_sec") and has_audio:
        vd = float(meta.get("duration_sec") or total)
        ad = float(meta["audio_duration_sec"])
        if abs((ad + offset) - vd) > 0.5:
            print("경고: 소리 길이(%.2f초 + 오프셋 %.2f)와 영상 길이(%.2f초)가 0.5초 넘게 다릅니다. 끝부분 싱크를 확인하십시오." % (ad, offset, vd))
    return out, total, info


# ---------- 자체 시험 ----------
def selftest(base=None):
    if not shutil.which("ffmpeg") or not shutil.which("ffprobe"):
        raise SystemExit("ffmpeg/ffprobe가 없습니다.")
    work = tempfile.mkdtemp(prefix="demorec_selftest_", dir=base)
    rec = os.path.join(work, "rec")
    os.makedirs(os.path.join(rec, "frames"))
    print("시험 폴더:", work)

    n = 60
    run(["ffmpeg", "-y", "-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i", "testsrc2=s=1920x1080:r=30",
         "-frames:v", str(n), "-q:v", "3", "-start_number", "0", os.path.join(rec, "frames", "f%06d.jpg")])
    run(["ffmpeg", "-y", "-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000:duration=2",
         "-ac", "2", "-c:a", "pcm_s16le", os.path.join(rec, "audio.wav")])

    rnd = random.Random(7)
    t = 0.35
    times = []
    for i in range(n):
        times.append(t)
        t += rnd.uniform(0.018, 0.07)  # 불규칙한 간격(평균 약 0.044초)
    tags = ["news"] * 20 + ["t03_form"] * 25 + ["t06_world"] * 15
    with open(os.path.join(rec, "frames.csv"), "w", encoding="utf-8") as f:
        f.write("index,time,tag\n")
        for i in range(n):
            f.write("%d,%.4f,%s\n" % (i, times[i], tags[i]))
    meta = {"width": 1920, "height": 1080, "frames": n, "frames_dropped": 0, "duration_sec": times[-1] - times[0] + 1 / 30,
            "sample_rate": 48000, "audio_duration_sec": 2.0, "audio_offset_sec": 0.1, "stop_reason": "selftest"}
    with open(os.path.join(rec, "meta.json"), "w", encoding="utf-8") as f:
        json.dump(meta, f)

    out, total, info = assemble(rec, preset="veryfast")
    v = next(s for s in info["streams"] if s["codec_type"] == "video")
    a = next((s for s in info["streams"] if s["codec_type"] == "audio"), None)
    dur = float(info["format"]["duration"])
    expect = round((times[-1] - times[0] + 1 / 30) * 30) / 30
    nb = int(v.get("nb_frames") or 0)
    ok = True

    def check(cond, msg):
        nonlocal ok
        print(("  통과  " if cond else "  실패  ") + msg)
        ok = ok and cond

    print("assemble 검사:")
    check(v["r_frame_rate"] == "30/1", "r_frame_rate %s == 30/1" % v["r_frame_rate"])
    check(v["avg_frame_rate"] == "30/1", "avg_frame_rate %s == 30/1" % v["avg_frame_rate"])
    check(int(v["width"]) == 1920 and int(v["height"]) == 1080, "크기 %sx%s" % (v["width"], v["height"]))
    check(v.get("pix_fmt") == "yuv420p", "pix_fmt %s" % v.get("pix_fmt"))
    check(abs(dur - expect) <= 0.05, "길이 %.3f초 (기대 %.3f초 = 마지막-첫 시각 + 1/30)" % (dur, expect))
    check(abs(nb - round(expect * 30)) <= 1, "프레임 수 %d (기대 %d)" % (nb, round(expect * 30)))
    check(a is not None and a.get("codec_name") == "aac" and int(a.get("sample_rate", 0)) == 48000, "소리 AAC 48kHz")
    check(os.path.exists(os.path.join(rec, "segments.txt")), "segments.txt 생김")
    with open(os.path.join(rec, "segments.txt"), encoding="utf-8") as f:
        seg = f.read()
    print(seg.rstrip())
    check(seg.count("t03_form") == 1 and "t06_world" in seg, "segments.txt에 구간 3개")

    # edit.py: 컷 2개 + 글자 카드 1개
    here = os.path.dirname(os.path.abspath(__file__))
    cuts = {
        "output": "demo.mp4",
        "fade_in": 0.3,
        "fade_out": 0.3,
        "items": [
            {"card": ["인간 실격", "비인간 개체 출입 심사"], "dur": 1.5, "fade": 0.3},
            {"src": "rec/full.mp4", "in": 0.1, "out": 1.0, "fade": 0.25},
            {"src": "rec/full.mp4", "in": 1.4, "out": 2.4},
        ],
    }
    cj = os.path.join(work, "cuts.json")
    with open(cj, "w", encoding="utf-8") as f:
        json.dump(cuts, f, ensure_ascii=False, indent=2)
    p = subprocess.run([sys.executable, os.path.join(here, "edit.py"), cj], text=True)
    check(p.returncode == 0, "edit.py 종료 코드 0")
    demo = os.path.join(work, "demo.mp4")
    if os.path.exists(demo):
        di = probe(demo)
        dv = next(s for s in di["streams"] if s["codec_type"] == "video")
        da = next((s for s in di["streams"] if s["codec_type"] == "audio"), None)
        dd = float(di["format"]["duration"])
        # 1.5 + 0.9 + 1.0 - 0.3(카드→컷) - 0.25(컷→컷)
        ex = 1.5 + 0.9 + 1.0 - 0.3 - 0.25
        print("edit 검사:")
        check(dv["r_frame_rate"] == "30/1", "demo r_frame_rate %s" % dv["r_frame_rate"])
        check(abs(dd - ex) <= 0.06, "demo 길이 %.3f초 (기대 %.3f초)" % (dd, ex))
        check(int(dv["width"]) == 1920 and int(dv["height"]) == 1080, "demo 크기 %sx%s" % (dv["width"], dv["height"]))
        check(da is not None, "demo 소리 있음")
    else:
        check(False, "demo.mp4 생김")
    print("자체 시험 " + ("통과" if ok else "실패") + ". 결과물: " + work)
    return 0 if ok else 1


def main():
    ap = argparse.ArgumentParser(description="데모 녹화 폴더 → full.mp4")
    ap.add_argument("folder", nargs="?")
    ap.add_argument("--fps", type=int, default=30)
    ap.add_argument("--crf", type=int, default=18)
    ap.add_argument("--preset", default="medium")
    ap.add_argument("--audio-shift", type=float, default=0.0, help="소리를 더 늦출 초(음수면 당김)")
    ap.add_argument("--out", default="full.mp4")
    ap.add_argument("--selftest", action="store_true")
    ap.add_argument("--dir", help="--selftest 작업 폴더를 만들 곳(기본: 시스템 임시 폴더)")
    a = ap.parse_args()
    if a.selftest:
        sys.exit(selftest(a.dir))
    if not a.folder:
        ap.error("녹화 폴더를 주십시오.")
    assemble(a.folder, a.fps, a.crf, a.preset, a.audio_shift, a.out)


if __name__ == "__main__":
    main()
