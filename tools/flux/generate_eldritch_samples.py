"""
Phase 1 AAA Art Pipeline for WenJianLu (Local RTX 4090 ComfyUI + Dual LoRA + Silhouette-Locked Eldritch Img2Img):
- Kills glossy AI photography plasticity using stacked Sumi-e Ink Wash + Dark Fantasy Illustration LoRAs,
  euler_ancestral + sgm_uniform, low FluxGuidance (2.4), and unified matte Xuan-paper grain/mist finishing.
- Generates pixel-aligned Normal (L1) + Eldritch Revelation (L4-L5) pairs using ComfyUI img2img + Eldritch Horror LoRA,
  so Godot's 5-stage ink-erosion shader can peel away the painted skin (画皮) seamlessly!
"""
import argparse
import json
import mimetypes
import shutil
import time
import urllib.request
import uuid
from pathlib import Path

import numpy as np
from PIL import Image, ImageEnhance, ImageFilter

COMFY_URL = "http://127.0.0.1:8188"
CKPT_NAME = "flux1-dev-fp8.safetensors"
LORA_INK = "_ink_wash_painting_style_flux_lora.safetensors"
LORA_DARK = "darkfantasy_illustration_v2.safetensors"
LORA_ELDRITCH = "dark-fantasy-eldritch-horror-flux-il-sdxl-sd1.5.safetensors"

STYLE_NORMAL_BG = (
    "traditional dark Chinese Song-dynasty sumi-e ink wash painting, dark fantasy illustration, "
    "heavy atmospheric mountain fog, painterly loose ink brushstrokes, poetic negative space, "
    "soft misty distant focus, muted desaturated charcoal slate and faded parchment ink palette, "
    "matte Xuan rice paper texture, haunting eerie quietude, subtle unease, no bright sunlight, "
    "zero text, zero letters, zero signature, zero seal stamp, zero border"
)

STYLE_NORMAL_CHAR = (
    "dark Chinese sumi-e ink wash painting, dark fantasy illustration, expressive loose dry-brush ink strokes, "
    "atmospheric misty silhouette, obscured face in deep shadow and ink veil, muted charcoal and faded slate-ochre washes, "
    "matte Xuan paper painterly finish, isolated centered full-body figure on plain pale foggy mist backdrop, "
    "not photorealistic, not glossy CGI, zero text, zero seal stamp, zero signature, zero frame"
)

STYLE_ELDRITCH_BG = (
    "eldritch horror, cosmic horror, dark fantasy illustration, traditional dark Chinese sumi-e ink wash painting, "
    "non-Euclidean nightmare sky tearing open into a hazy colossal celestial void eye, writhing black ink tendrils "
    "bleeding through thick mist, Beksiński and Bloodborne cosmic dread, soft painterly fog and matte Xuan paper grain, "
    "desaturated abyssal ink-black ash-grey and muted bruised crimson-gold glow, zero text, zero seal stamp"
)

STYLE_ELDRITCH_CHAR = (
    "eldritch horror, cosmic horror, dark fantasy illustration, traditional dark Chinese sumi-e ink wash painting, "
    "grotesque Lovecraftian body horror silhouette, unsettling impossible anatomy emerging from ink mist, "
    "Beksiński and Bloodborne painterly nightmare, loose bleeding charcoal ink brushstrokes, muted bruised crimson "
    "and sickly pale bone highlights, isolated on plain foggy backdrop, not glossy 3D, zero text, zero seal stamp"
)

PHASE1_SAMPLES = [
    {
        "stem": "bg_act1_qingcheng_gate",
        "kind": "bg",
        "output": "godot/Assets/Art/Backgrounds/bg_act1_qingcheng_gate.png",
        "eldritch_output": "godot/Assets/Art/Backgrounds/bg_act1_qingcheng_gate_eldritch.png",
        "width": 1280,
        "height": 720,
        "seed": 409011,
        "denoise_eldritch": 0.68,
        "normal_prompt": (
            "Wide atmospheric Chinese ink-wash courtyard of an ancient abandoned Taoist mountain gate on Mount Qingcheng "
            "shrouded in thick eerie night fog, weathered stone flags in foreground with wide open dark floor space "
            "for combatants on left and right, twisted gnarled pines half-dissolved in ink mist, two tiny dying red paper "
            "lanterns barely glowing in the gloom, bleak cold moonless overcast mist"
        ),
        "eldritch_prompt": (
            "Same Taoist mountain gate courtyard twisted into an eldritch cosmic nightmare, the misty sky above the gate "
            "splits open into a gigantic hazy vertical celestial eye radiating pale gold-crimson fog, impossible inverted "
            "shadowy monoliths and writhing black ink tendrils curling around the tiled eaves and gnarled pines, "
            "cracked stone courtyard oozing dark ink mist and faint glowing runes, suffocating Lovecraftian dread"
        ),
    },
    {
        "stem": "hero_wuxia_wanderer",
        "kind": "char",
        "output": "godot/Assets/Art/Characters/hero_wuxia_wanderer.png",
        "eldritch_output": None,
        "width": 768,
        "height": 1024,
        "seed": 409022,
        "normal_prompt": (
            "Full-body lone wandering Wuxia debt-collector swordsman facing three-quarters right, wide weathered tattered "
            "bamboo hat casting complete ink shadow over his eyes and face, heavy ragged dark charcoal cloak with "
            "ink-bleed tattered hem dissolving into mist, gripping a scarred dark iron sword pointed down, "
            "worn wooden abacus and red-string debt ledger tied at his waist, gaunt stoic silhouette"
        ),
    },
    {
        "stem": "enemy_01_sword_boy",
        "kind": "char",
        "output": "godot/Assets/Art/Enemies/enemy_01_sword_boy.png",
        "eldritch_output": "godot/Assets/Art/Enemies/enemy_01_sword_boy_eldritch.png",
        "width": 768,
        "height": 1024,
        "seed": 409033,
        "denoise_eldritch": 0.70,
        "normal_prompt": (
            "Full-body eerie gaunt Taoist sword disciple facing left, wearing faded oversized charcoal-slate Taoist robes, "
            "head slightly tilted at an unnatural stiff puppet-like angle, face veiled in dark ink shadow and wispy pale mist, "
            "holding a thin cold steel sword with stiff unnaturally long pale fingers, haunting quiet stillness"
        ),
        "eldritch_prompt": (
            "Same gaunt Taoist disciple silhouette ruptured into a horrific Lovecraftian bone-sword parasite, "
            "a jagged translucent pale spine-bone sword erupting upward out of his split throat and arched back, "
            "both arms hanging unnaturally broken with reversed puppet joints, face dissolved into a weeping black ink hollow "
            "with faint pale gold slit eyes peering from the dark mist, tattered soaked dark robes, cosmic body horror"
        ),
    },
    {
        "stem": "enemy_03_sweeper",
        "kind": "char",
        "output": "godot/Assets/Art/Enemies/enemy_03_sweeper.png",
        "eldritch_output": "godot/Assets/Art/Enemies/enemy_03_sweeper_eldritch.png",
        "width": 768,
        "height": 1024,
        "seed": 409044,
        "denoise_eldritch": 0.70,
        "normal_prompt": (
            "Full-body hunched old Taoist temple sweeper facing left, shrouded in patched ragged dark grey-black robes "
            "and a deep frayed cowl hiding his face in ink shadow, leaning on a tall gnarled black bamboo broom "
            "whose bristles trail faint wisps of dark dust and ink mist, eerie stooped silhouette"
        ),
        "eldritch_prompt": (
            "Same hunched cloaked sweeper silhouette transformed into an indescribable Lovecraftian tentacle scavenger, "
            "the bamboo broom splits into a writhing mass of wet glistening black ink tentacles and pale bone hooks, "
            "tattered robe gaping open to reveal coiled abyssal tendrils and clusters of dim pale eyes peering from inside "
            "the empty shadowed hood, dark cosmic ink spores drifting off the hem"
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
        res = json.loads(resp.read().decode("utf-8"))
        return res["name"]


def build_dual_lora_txt2img(
    prompt: str,
    width: int,
    height: int,
    seed: int,
    steps: int,
    guidance: float,
    loras: list[tuple[str, float]],
) -> dict:
    wf: dict = {
        "4": {"class_type": "CheckpointLoaderSimple", "inputs": {"ckpt_name": CKPT_NAME}},
        "5": {"class_type": "EmptySD3LatentImage", "inputs": {"width": width, "height": height, "batch_size": 1}},
    }
    model_ref = ["4", 0]
    clip_ref = ["4", 1]
    for i, (lora_name, weight) in enumerate(loras):
        nid = str(20 + i)
        wf[nid] = {
            "class_type": "LoraLoader",
            "inputs": {
                "lora_name": lora_name,
                "strength_model": weight,
                "strength_clip": weight,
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
    wf["9"] = {"class_type": "SaveImage", "inputs": {"filename_prefix": "wjl_dual_lora", "images": ["8", 0]}}
    return wf


def build_dual_lora_img2img(
    uploaded_name: str,
    prompt: str,
    seed: int,
    steps: int,
    guidance: float,
    denoise: float,
    loras: list[tuple[str, float]],
) -> dict:
    wf: dict = {
        "4": {"class_type": "CheckpointLoaderSimple", "inputs": {"ckpt_name": CKPT_NAME}},
        "11": {"class_type": "LoadImage", "inputs": {"image": uploaded_name}},
        "12": {"class_type": "VAEEncode", "inputs": {"pixels": ["11", 0], "vae": ["4", 2]}},
    }
    model_ref = ["4", 0]
    clip_ref = ["4", 1]
    for i, (lora_name, weight) in enumerate(loras):
        nid = str(20 + i)
        wf[nid] = {
            "class_type": "LoraLoader",
            "inputs": {
                "lora_name": lora_name,
                "strength_model": weight,
                "strength_clip": weight,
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
            "denoise": denoise,
            "model": model_ref,
            "positive": ["10", 0],
            "negative": ["7", 0],
            "latent_image": ["12", 0],
        },
    }
    wf["8"] = {"class_type": "VAEDecode", "inputs": {"samples": ["3", 0], "vae": ["4", 2]}}
    wf["9"] = {"class_type": "SaveImage", "inputs": {"filename_prefix": "wjl_eldritch", "images": ["8", 0]}}
    return wf


def run_workflow(server: str, wf: dict, out_path: Path) -> None:
    res = post_json(f"{server}/prompt", {"prompt": wf})
    pid = res["prompt_id"]
    print(f"[Queue] {out_path.name} -> {pid}", flush=True)
    while True:
        hist = get_json(f"{server}/history/{pid}")
        if pid in hist:
            status = hist[pid].get("status", {})
            if status.get("status_str") == "error":
                raise RuntimeError(f"ComfyUI error on {out_path.name}: {status}")
            img_info = hist[pid]["outputs"]["9"]["images"][0]
            url = (
                f"{server}/view?filename={img_info['filename']}"
                f"&subfolder={img_info.get('subfolder', '')}&type={img_info.get('type', 'output')}"
            )
            out_path.parent.mkdir(parents=True, exist_ok=True)
            with urllib.request.urlopen(url, timeout=60) as r:
                out_path.write_bytes(r.read())
            print(f"[Saved Raw] {out_path}", flush=True)
            return
        time.sleep(0.5)


def apply_atmospheric_xuan_finish(img_path: Path, is_bg: bool, is_eldritch: bool, seed: int) -> None:
    """Unify all assets into a cohesive matte Xuan-paper ink-wash tonal space with subtle painterly haze & grain."""
    img = Image.open(img_path).convert("RGB")
    w, h = img.size

    # Slight desaturation & matte tonal restraint so zero glossy AI neon remains
    img = ImageEnhance.Color(img).enhance(0.76 if not is_eldritch else 0.82)
    img = ImageEnhance.Contrast(img).enhance(1.06 if not is_eldritch else 1.12)

    if is_bg:
        # Subtle radial atmospheric depth-of-field softening toward outer frame edges
        soft = img.filter(ImageFilter.GaussianBlur(radius=2.2 if not is_eldritch else 2.8))
        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
        nx = (xx / w - 0.5) * 2.0
        ny = (yy / h - 0.5) * 2.0
        dist = np.sqrt(nx * nx * 0.85 + ny * ny * 1.15)
        blur_mask = np.clip((dist - 0.35) / 0.75, 0.0, 0.72)[..., None]

        arr = np.array(img, dtype=np.float32)
        soft_arr = np.array(soft, dtype=np.float32)
        arr = arr * (1.0 - blur_mask) + soft_arr * blur_mask

        # Atmospheric dark ink vignette
        vig = np.clip(1.0 - np.clip((dist - 0.45) / 0.95, 0.0, 1.0) * (0.36 if not is_eldritch else 0.48), 0.48, 1.0)[..., None]
        arr = arr * vig
    else:
        arr = np.array(img, dtype=np.float32)

    # Organic matte Xuan-paper / film micro-grain
    rng = np.random.default_rng(seed)
    grain = rng.normal(0.0, 3.6 if is_bg else 2.8, size=(h, w, 1)).astype(np.float32)
    arr = np.clip(arr + grain, 0, 255).astype(np.uint8)
    Image.fromarray(arr, mode="RGB").save(img_path, format="PNG", optimize=True)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--server", default=COMFY_URL)
    parser.add_argument("--steps", type=int, default=24)
    parser.add_argument("--guidance", type=float, default=2.4)
    args = parser.parse_args()

    raw_backup = Path(r"C:\AI\ComfyUI\phase1_raw")
    raw_backup.mkdir(parents=True, exist_ok=True)

    normal_loras = [(LORA_INK, 0.70), (LORA_DARK, 0.58)]
    eldritch_loras = [(LORA_ELDRITCH, 0.78), (LORA_INK, 0.58), (LORA_DARK, 0.45)]

    for item in PHASE1_SAMPLES:
        is_bg = item["kind"] == "bg"
        out_normal = Path(item["output"])
        full_normal = f"{item['normal_prompt']}, {STYLE_NORMAL_BG if is_bg else STYLE_NORMAL_CHAR}"

        wf_normal = build_dual_lora_txt2img(
            prompt=full_normal,
            width=item["width"],
            height=item["height"],
            seed=item["seed"],
            steps=args.steps,
            guidance=args.guidance,
            loras=normal_loras,
        )
        run_workflow(args.server, wf_normal, out_normal)
        shutil.copy2(out_normal, raw_backup / out_normal.name)
        apply_atmospheric_xuan_finish(out_normal, is_bg=is_bg, is_eldritch=False, seed=item["seed"])

        if item.get("eldritch_output"):
            out_eld = Path(item["eldritch_output"])
            uploaded = upload_image(args.server, raw_backup / out_normal.name)
            full_eld = f"{item['eldritch_prompt']}, {STYLE_ELDRITCH_BG if is_bg else STYLE_ELDRITCH_CHAR}"
            wf_eld = build_dual_lora_img2img(
                uploaded_name=uploaded,
                prompt=full_eld,
                seed=item["seed"] + 666,
                steps=args.steps,
                guidance=args.guidance + 0.3,
                denoise=item["denoise_eldritch"],
                loras=eldritch_loras,
            )
            run_workflow(args.server, wf_eld, out_eld)
            shutil.copy2(out_eld, raw_backup / out_eld.name)
            apply_atmospheric_xuan_finish(out_eld, is_bg=is_bg, is_eldritch=True, seed=item["seed"] + 666)


if __name__ == "__main__":
    main()
