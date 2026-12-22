"""
Phase 1C Daogui-Style (道诡异仙 / refer/) Chinese Folk-Occult Ink-Line Watercolor Pipeline (Local RTX 4090, 0 Cloud Quota).
Directly conditions FLUX.1-dev on the user's refer/ artworks via official FLUX.1-Redux-dev + SigCLIP Vision
(at balanced style strength 0.32-0.34) stacked with Chinese ink-watercolor + Junji Ito + Sumi-e LoRAs.
Produces soft, expressive, non-HD 2D hand-inked outline + dirty stained watercolor washes on aged Xuan paper
with ghostly dry-ink deity silhouettes etched in the background — ZERO Western demons, ZERO glossy 3D CGI!
"""
import argparse
import json
import mimetypes
import time
import urllib.request
import uuid
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageEnhance, ImageFilter, ImageFont

COMFY_URL = "http://127.0.0.1:8188"
CKPT_NAME = "flux1-dev-fp8.safetensors"
REDUX_MODEL = "flux1-redux-dev.safetensors"
CLIP_VISION = "sigclip_vision_patch14_384.safetensors"

LORA_INK_WC = "ink_watercolor_hybrid_flux.safetensors"
LORA_ITO = "Junji_Ito_Style_F1D.safetensors"
LORA_SUMIE = "_ink_wash_painting_style_flux_lora.safetensors"

STYLE_BASE = (
    "Traditional Chinese folk horror character concept illustration on aged dirty grey-beige Xuan rice paper, "
    "jitostyle, 2D flat hand-inked loose charcoal brush outlines with sparse dirty stained watercolor washes, "
    "impressionistic Chinese ink-wash elegance prioritizing eerie silhouette over hyper-detailed realism, "
    "soft muted dusty palette of corpse-white ash-grey skin, faded dried-blood plum, soiled slate-indigo, "
    "tarnished bronze and tea-stain splatters. Faint ghostly pencil-like dry-ink sketch of a colossal horrific "
    "deity looms barely visible in the weathered paper background behind the character. "
    "Quiet suffocating Chinese uncanny valley dread, not 3D render, not photorealistic, not sharp digital HD, "
    "zero text, zero Chinese characters, zero watermark, zero logo."
)

DAOGUI_SAMPLES = [
    {
        "stem": "dg_01_qingfeng",
        "title": "01 清风道长 · 千腕算盘客",
        "refer": r"c:\Users\A\Desktop\game1\refer\ScreenShot_2026-12-23_011100_094.png",
        "redux_strength": 0.34,
        "seed": 310101,
        "prompt": (
            "Full-body tall eerie Chinese Taoist chief accountant standing motionless, wearing a long faded dirty "
            "crimson-plum Taoist robe covered in faint stained talisman lines and a deep pointed hood that hides his "
            "face in pitch-black ink emptiness. Six slender corpse-pale ash-grey arms tied with thin red strings at "
            "the wrists gracefully emerge symmetrically from his wide sleeves, elongated pale fingers posing delicate "
            "Taoist hand mudras while two lower hands cradle a rusted tarnished-bronze abacus strung with pale bone beads."
        ),
    },
    {
        "stem": "dg_02_gatekeeper",
        "title": "02 山门知客 · 傩面剥皮客",
        "refer": r"c:\Users\A\Desktop\game1\refer\ScreenShot_2026-12-23_011052_505.png",
        "redux_strength": 0.34,
        "seed": 310102,
        "prompt": (
            "Full-body uncanny short-statured Taoist gatekeeper standing silently facing front, wearing an enormous "
            "double-stacked tarnished antique bronze Chinese Nuo-opera grimacing face mask twice as big as his torso "
            "with hollow staring eyes and gaping teeth, draped in faded dirty sage-green and charcoal-ink patched robes "
            "hanging over pale cloth shoes, one thin corpse-white hand peeking from a wide sleeve holding a stained red paper slip."
        ),
    },
    {
        "stem": "dg_03_sword_boy",
        "title": "03 闭关剑童 · 剑骨寄生体",
        "refer": r"c:\Users\A\Desktop\game1\refer\ScreenShot_2026-12-23_010939_917.png",
        "redux_strength": 0.32,
        "seed": 310103,
        "prompt": (
            "Full-body gaunt ghostly young Chinese Taoist sword disciple standing barefoot in soiled loose dusty-brown "
            "and charcoal robes and a tall crooked pointed cloth hood. Corpse-white lifeless face with hollow dead eyes "
            "glancing sideways, neck stained with creeping dark ink lesions where a pale crooked bone-sword hilt quietly "
            "protrudes from his collar, elongated thin bony white fingers gripping a dull narrow iron blade pointing down."
        ),
    },
    {
        "stem": "dg_04_sweeper",
        "title": "04 扫叶老道 · 尸斑触须扫",
        "refer": r"c:\Users\A\Desktop\game1\refer\ScreenShot_2026-12-23_011019_161.png",
        "redux_strength": 0.32,
        "seed": 310104,
        "prompt": (
            "Full-body hunched creepy Chinese temple sweeper in dirty faded plum-grey ragged Taoist robes and stained "
            "cloth shoes, half of his corpse-white face horribly pitted with tiny dark hollow ink pores and lifeless "
            "staring eyes, elongated crooked spider-like pale fingers clutching a gnarled bamboo broom whose wet dark "
            "bristles silently dissolve into tangled pale human fingers and dripping ink stains on the aged paper floor."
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


def upload_image(server: str, img_path: Path) -> str:
    boundary = f"----WenJianLu{uuid.uuid4().hex}"
    mime = mimetypes.guess_type(img_path.name)[0] or "image/png"
    body = (
        f"--{boundary}\r\n"
        f'Content-Disposition: form-data; name="image"; filename="{img_path.name}"\r\n'
        f"Content-Type: {mime}\r\n\r\n"
    ).encode("utf-8") + img_path.read_bytes() + f"\r\n--{boundary}--\r\n".encode("utf-8")
    req = urllib.request.Request(
        f"{server}/upload/image",
        data=body,
        headers={"Content-Type": f"multipart/form-data; boundary={boundary}"},
    )
    with urllib.request.urlopen(req, timeout=60) as resp:
        return json.loads(resp.read().decode("utf-8"))["name"]


def build_daogui_redux_workflow(
    prompt: str,
    uploaded_refer: str,
    redux_strength: float,
    seed: int,
    steps: int,
    guidance: float,
) -> dict:
    wf: dict = {
        "4": {"class_type": "CheckpointLoaderSimple", "inputs": {"ckpt_name": CKPT_NAME}},
        "5": {"class_type": "EmptySD3LatentImage", "inputs": {"width": 768, "height": 1024, "batch_size": 1}},
        "30": {"class_type": "StyleModelLoader", "inputs": {"style_model_name": REDUX_MODEL}},
        "31": {"class_type": "CLIPVisionLoader", "inputs": {"clip_name": CLIP_VISION}},
        "32": {"class_type": "LoadImage", "inputs": {"image": uploaded_refer}},
        "33": {"class_type": "CLIPVisionEncode", "inputs": {"clip_vision": ["31", 0], "image": ["32", 0], "crop": "center"}},
    }

    model_ref = ["4", 0]
    clip_ref = ["4", 1]
    loras = [
        (LORA_INK_WC, 0.68),
        (LORA_ITO, 0.42),
        (LORA_SUMIE, 0.38),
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
    wf["34"] = {
        "class_type": "StyleModelApply",
        "inputs": {
            "conditioning": ["10", 0],
            "style_model": ["30", 0],
            "clip_vision_output": ["33", 0],
            "strength": redux_strength,
            "strength_type": "multiply",
        },
    }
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
            "positive": ["34", 0],
            "negative": ["7", 0],
            "latent_image": ["5", 0],
        },
    }
    wf["8"] = {"class_type": "VAEDecode", "inputs": {"samples": ["3", 0], "vae": ["4", 2]}}
    wf["9"] = {"class_type": "SaveImage", "inputs": {"filename_prefix": "wjl_daogui", "images": ["8", 0]}}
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


def apply_daogui_soft_scroll_finish(src_path: Path, dst_path: Path, seed: int) -> None:
    """Soften digital razor sharpness ('不能太高清，水墨讲究形似') into aged scanned Xuan-paper scroll texture."""
    img = Image.open(src_path).convert("RGB")
    soft = img.filter(ImageFilter.GaussianBlur(radius=0.75))
    img = Image.blend(img, soft, 0.55)
    img = ImageEnhance.Color(img).enhance(0.84)

    arr = np.array(img, dtype=np.float32)
    h, w, _ = arr.shape
    rng = np.random.default_rng(seed)
    grain = rng.normal(0.0, 3.2, size=(h, w, 1)).astype(np.float32)
    arr = np.clip(arr + grain, 0, 255).astype(np.uint8)
    Image.fromarray(arr, mode="RGB").save(dst_path, format="PNG", optimize=True)


def build_daogui_gallery(out_dir: Path, gallery_path: Path) -> None:
    tile_w, tile_h = 384, 512
    pad = 22
    header_h = 48
    label_h = 34
    w = pad + 4 * (tile_w + pad)
    h = pad + header_h + tile_h + label_h + pad
    canvas = Image.new("RGB", (w, h), (22, 21, 20))
    draw = ImageDraw.Draw(canvas)

    try:
        font = ImageFont.truetype(r"C:\Windows\Fonts\msyh.ttc", 20)
        font_sm = ImageFont.truetype(r"C:\Windows\Fonts\msyh.ttc", 16)
    except Exception:
        font = ImageFont.load_default()
        font_sm = font

    draw.text((pad, 14), "《问剑录》第一幕 · 道诡水墨线描淡彩样板（参考 refer/ · FLUX.1-Redux + 水墨淡彩 + 伊藤线稿 · 去高清形似）", fill=(232, 224, 210), font=font)

    for idx, item in enumerate(DAOGUI_SAMPLES):
        x = pad + idx * (tile_w + pad)
        y = pad + header_h
        img = Image.open(out_dir / f"{item['stem']}.png").resize((tile_w, tile_h), Image.LANCZOS)
        canvas.paste(img, (x, y))
        draw.rectangle([x, y, x + tile_w, y + tile_h + label_h], outline=(68, 63, 56), width=1)
        draw.rectangle([x + 1, y + tile_h, x + tile_w - 1, y + tile_h + label_h - 1], fill=(28, 27, 25))
        draw.text((x + 12, y + tile_h + 6), item["title"], fill=(228, 218, 200), font=font_sm)

    canvas.save(gallery_path, format="PNG", optimize=True)
    print(f"[Gallery] Saved {gallery_path}", flush=True)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--server", default=COMFY_URL)
    parser.add_argument("--out-dir", default=r"C:\Users\A\.gemini\antigravity\brain\571223f9-d2a5-439b-bd57-760eff986ca4")
    parser.add_argument("--steps", type=int, default=22)
    parser.add_argument("--guidance", type=float, default=2.2)
    args = parser.parse_args()

    out_dir = Path(args.out_dir)
    raw_dir = out_dir / "scratch" / "daogui_raw"
    raw_dir.mkdir(parents=True, exist_ok=True)

    for item in DAOGUI_SAMPLES:
        uploaded_ref = upload_image(args.server, Path(item["refer"]))
        full_prompt = f"{item['prompt']} {STYLE_BASE}"
        wf = build_daogui_redux_workflow(
            prompt=full_prompt,
            uploaded_refer=uploaded_ref,
            redux_strength=item["redux_strength"],
            seed=item["seed"],
            steps=args.steps,
            guidance=args.guidance,
        )
        raw_path = raw_dir / f"{item['stem']}_raw.png"
        run_comfy(args.server, wf, raw_path)
        apply_daogui_soft_scroll_finish(raw_path, out_dir / f"{item['stem']}.png", item["seed"])

    build_daogui_gallery(out_dir, out_dir / "daogui_refer_gallery.png")


if __name__ == "__main__":
    main()
