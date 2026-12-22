"""
Phase 1B Pure High-Res Hand-Drawn Chinese Folk-Horror Grotesque Monsters (Local RTX 4090 ComfyUI, ZERO Pixel/Mosaic!).
Uses 3 stacked non-pixel LoRAs (Eldritch Horror + Dark Fantasy Illustration + Chinese Ink Wash)
to generate unforgettable grotesque Chinese folk-horror RPG battle illustrations on uniform pitch black #000000.
"""
import argparse
import json
import time
import urllib.request
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

COMFY_URL = "http://127.0.0.1:8188"
CKPT_NAME = "flux1-dev-fp8.safetensors"
LORA_ELDRITCH = "dark-fantasy-eldritch-horror-flux-il-sdxl-sd1.5.safetensors"
LORA_DARK = "darkfantasy_illustration_v2.safetensors"
LORA_INK = "_ink_wash_painting_style_flux_lora.safetensors"

STYLE_PREFIX = (
    "One original grotesque hand-drawn Chinese folk horror RPG monster illustration, "
    "traditional dark sumi-e ink wash and eerie antique woodblock engraving style. "
    "Disturbing surreal exaggerated anatomy, rough expressive black brush contours, cross-hatched hard ink shadows, "
    "dirty limited mineral pigment palette of faded indigo, bruised ochre, sallow bone and dried cinnabar blood. "
    "Flat 2D painterly hand-drawn finish, Junji Ito and Darkest Dungeon meets traditional Chinese ghost scroll, "
    "not glossy 3D, not photographic, not pixelated. "
)

STYLE_SUFFIX = (
    " The whole creature silhouette fits inside the frame with generous breathing room. "
    "One single isolated grotesque monster on uniform pitch black background, "
    "no scenery, no border, no letters, no seal stamp, no UI."
)

MONSTERS = [
    {
        "stem": "fh_01_sword_boy",
        "title": "01 青城·剑骨寄生体（断肢剑阵）",
        "seed": 202611,
        "body": (
            "A gaunt pale young Taoist sword disciple in tattered patched indigo-black robes and topknot, "
            "bowing with terrible sincere polite joy while his neck splits vertically wide open and a serrated "
            "translucent pale vertebral bone-sword erupts straight upward out of his grinning throat. "
            "Six severed pale human forearms pierced through the wrists by flying rusted iron swords float symmetrically "
            "around his body like a grotesque sword array, stitched cuffs dripping dark ink and red thread."
        ),
    },
    {
        "stem": "fh_02_gatekeeper",
        "title": "02 山门·笑面剥皮客（开衣迎客）",
        "seed": 202612,
        "body": (
            "An excessively polite gaunt old Chinese Taoist gatekeeper pulling his heavy tattered slate-indigo robe "
            "wide open like wings in a welcoming gesture. The entire inner lining of his open robe is stitched with "
            "rows of twelve identical wide-grinning peeled pale human faces sewn directly onto the cloth with red thread. "
            "His own mouth splits ear-to-ear with crooked teeth and glazed eyes, while one painfully thin outstretched arm "
            "politely offers the viewer a stamped crimson debt receipt scroll. Terrible sincere hospitality."
        ),
    },
    {
        "stem": "fh_03_sweeper",
        "title": "03 青城·触须清道夫（百指扫尘）",
        "seed": 202613,
        "body": (
            "A grotesquely hunched old Chinese temple sweeper in filthy patched grey-indigo cotton robes and dirty bandages, "
            "with a second upside-down glazed-eye human face stitched directly into his collar by thick red thread. "
            "He grips a gnarled bamboo broom whose lower bristles mutate into a writhing fan of dozens of pale scuttling "
            "human fingers, crooked knuckles, and wet black hair-tendrils sweeping across the floor. Creepy sincere smile."
        ),
    },
    {
        "stem": "fh_04_boss_qingfeng",
        "title": "04 关底Boss·千腕人牙算盘客",
        "seed": 202614,
        "body": (
            "A towering sinister Taoist chief accountant in ornate tattered dark ochre and indigo scholar-priest robes "
            "and tall crooked bronze crown. His split-open chest cavity holds a gigantic rusted iron abacus strung with "
            "yellowing human molar teeth and staring glazed eyeballs instead of wooden beads. "
            "Sixteen painfully thin pale stitched arms fan radially behind his back like a twisted Thousand-Armed deity, "
            "all fingers frantically clicking the tooth-beads while his face splits into a gigantic crooked toothy grin."
        ),
    },
]


def post_json(url: str, payload: dict) -> dict:
    data = json.dumps(payload).encode("utf-8")
    req = urllib.request.Request(url, data=data, headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=60) as resp:
        return json.loads(resp.read().decode("utf-8"))


def get_json(url: str) -> dict:
    with urllib.request.urlopen(url, timeout=60) as resp:
        return json.loads(resp.read().decode("utf-8"))


def build_workflow(prompt: str, seed: int, steps: int, guidance: float) -> dict:
    wf: dict = {
        "4": {"class_type": "CheckpointLoaderSimple", "inputs": {"ckpt_name": CKPT_NAME}},
        "5": {"class_type": "EmptySD3LatentImage", "inputs": {"width": 1024, "height": 1024, "batch_size": 1}},
    }
    model_ref = ["4", 0]
    clip_ref = ["4", 1]
    loras = [
        (LORA_ELDRITCH, 0.85),
        (LORA_DARK, 0.60),
        (LORA_INK, 0.52),
    ]
    for i, (lname, w) in enumerate(loras):
        nid = str(20 + i)
        wf[nid] = {
            "class_type": "LoraLoader",
            "inputs": {
                "lora_name": lname,
                "strength_model": w,
                "strength_clip": w,
                "model": model_ref,
                "clip": clip_ref,
            },
        }
        model_ref = [nid, 0]
        clip_ref = [nid, 1]

    wf["6"] = {"class_type": "CLIPTextEncode", "inputs": {"text": prompt, "clip": clip_ref}}
    wf["10"] = {"class_type": "FluxGuidance", "inputs": {"guidance": guidance, "conditioning": ["6", 0]}}
    wf["7"] = {"class_type": "ConditioningZeroOut", "inputs": {"conditioning": ["6", 0]}}
    wf["3"] = {
        "class_type": "KSampler",
        "inputs": {
            "seed": seed,
            "steps": steps,
            "cfg": 1.0,
            "sampler_name": "euler_ancestral",
            "scheduler": "sgm_uniform",
            "denoise": 1.0,
            "model": model_ref,
            "positive": ["10", 0],
            "negative": ["7", 0],
            "latent_image": ["5", 0],
        },
    }
    wf["8"] = {"class_type": "VAEDecode", "inputs": {"samples": ["3", 0], "vae": ["4", 2]}}
    wf["9"] = {"class_type": "SaveImage", "inputs": {"filename_prefix": "wjl_folk_hd", "images": ["8", 0]}}
    return wf


def run_comfy(server: str, wf: dict, out_path: Path) -> None:
    res = post_json(f"{server}/prompt", {"prompt": wf})
    pid = res["prompt_id"]
    print(f"[Queue] {out_path.name} -> {pid}", flush=True)
    while True:
        try:
            hist = get_json(f"{server}/history/{pid}")
        except Exception:
            time.sleep(0.8)
            continue
        if pid in hist:
            status = hist[pid].get("status", {})
            if status.get("status_str") == "error":
                raise RuntimeError(f"ComfyUI error on {out_path.name}: {status}")
            info = hist[pid]["outputs"]["9"]["images"][0]
            url = f"{server}/view?filename={info['filename']}&subfolder={info.get('subfolder','')}&type={info.get('type','output')}"
            out_path.parent.mkdir(parents=True, exist_ok=True)
            with urllib.request.urlopen(url, timeout=60) as r:
                out_path.write_bytes(r.read())
            print(f"[Saved] {out_path}", flush=True)
            return
        time.sleep(0.6)


def clean_pitch_black_hd(src_path: Path, dst_hd: Path, seed: int) -> None:
    img = Image.open(src_path).convert("RGB")
    arr = np.array(img, dtype=np.float32)
    luma = arr[..., 0] * 0.299 + arr[..., 1] * 0.587 + arr[..., 2] * 0.114
    # Keep pure pitch black outside monster silhouette + add whisper-fine matte paper grain on creature
    rng = np.random.default_rng(seed)
    grain = rng.normal(0.0, 2.4, size=(arr.shape[0], arr.shape[1], 1)).astype(np.float32)
    fg = np.clip(arr + grain, 0, 255)
    cleaned = np.where((luma < 14.0)[..., None], 0.0, fg).astype(np.uint8)
    Image.fromarray(cleaned, mode="RGB").save(dst_hd, format="PNG", optimize=True)


def build_gallery_2x2(out_dir: Path, gallery_path: Path) -> None:
    tile = 512
    pad = 24
    header_h = 48
    label_h = 34
    w = pad + 2 * (tile + pad)
    h = pad + header_h + 2 * (tile + label_h + pad)
    canvas = Image.new("RGB", (w, h), (16, 15, 15))
    draw = ImageDraw.Draw(canvas)

    try:
        font = ImageFont.truetype(r"C:\Windows\Fonts\msyh.ttc", 20)
        font_sm = ImageFont.truetype(r"C:\Windows\Fonts\msyh.ttc", 16)
    except Exception:
        font = ImageFont.load_default()
        font_sm = font

    draw.text((pad, 14), "《问剑录》第一幕 · 高精暗黑手绘中式民俗克苏鲁样板（无马赛克 · 本机 4090 三 LoRA 生成）", fill=(238, 226, 206), font=font)

    for idx, m in enumerate(MONSTERS):
        col = idx % 2
        row = idx // 2
        x = pad + col * (tile + pad)
        y = pad + header_h + row * (tile + label_h + pad)
        img = Image.open(out_dir / f"{m['stem']}_hd.png").resize((tile, tile), Image.LANCZOS)
        canvas.paste(img, (x, y))
        draw.rectangle([x, y, x + tile, y + tile + label_h], outline=(58, 52, 46), width=1)
        draw.rectangle([x + 1, y + tile, x + tile - 1, y + tile + label_h - 1], fill=(24, 22, 22))
        draw.text((x + 12, y + tile + 6), m["title"], fill=(228, 214, 194), font=font_sm)

    canvas.save(gallery_path, format="PNG", optimize=True)
    print(f"[Gallery] Saved {gallery_path}", flush=True)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--server", default=COMFY_URL)
    parser.add_argument("--out-dir", default=r"C:\Users\A\.gemini\antigravity\brain\571223f9-d2a5-439b-bd57-760eff986ca4")
    parser.add_argument("--steps", type=int, default=26)
    parser.add_argument("--guidance", type=float, default=2.8)
    parser.add_argument("--only", default="")
    args = parser.parse_args()

    out_dir = Path(args.out_dir)
    raw_dir = out_dir / "scratch" / "folk_horror_hd"
    raw_dir.mkdir(parents=True, exist_ok=True)
    only_set = {s.strip() for s in args.only.split(",") if s.strip()} if args.only else set()

    for m in MONSTERS:
        if only_set and m["stem"] not in only_set:
            continue
        prompt = STYLE_PREFIX + m["body"] + STYLE_SUFFIX
        wf = build_workflow(prompt, m["seed"], args.steps, args.guidance)
        raw_path = raw_dir / f"{m['stem']}_raw.png"
        run_comfy(args.server, wf, raw_path)
        clean_pitch_black_hd(raw_path, out_dir / f"{m['stem']}_hd.png", m["seed"])

    if all((out_dir / f"{m['stem']}_hd.png").exists() for m in MONSTERS):
        build_gallery_2x2(out_dir, out_dir / "folk_horror_gallery.png")


if __name__ == "__main__":
    main()
