"""
Batch art generator for WenJianLu using local RTX 4090 ComfyUI + FLUX.1 FP8 API (http://127.0.0.1:8188).
Writes images directly into godot/Assets/Art/... where ArtAssetRegistry.cs auto-loads them by exact ID.
"""
import argparse
import json
import os
import time
import urllib.request
from pathlib import Path


def post_json(url: str, payload: dict) -> dict:
    data = json.dumps(payload).encode("utf-8")
    req = urllib.request.Request(url, data=data, headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=60) as resp:
        return json.loads(resp.read().decode("utf-8"))


def get_json(url: str) -> dict:
    with urllib.request.urlopen(url, timeout=60) as resp:
        return json.loads(resp.read().decode("utf-8"))


def build_flux_workflow(ckpt_name: str, prompt: str, width: int, height: int, seed: int, steps: int, guidance: float) -> dict:
    is_schnell = "schnell" in ckpt_name.lower()
    workflow = {
        "4": {"class_type": "CheckpointLoaderSimple", "inputs": {"ckpt_name": ckpt_name}},
        "5": {"class_type": "EmptySD3LatentImage", "inputs": {"width": width, "height": height, "batch_size": 1}},
        "6": {"class_type": "CLIPTextEncode", "inputs": {"text": prompt, "clip": ["4", 1]}},
        "7": {"class_type": "ConditioningZeroOut", "inputs": {"conditioning": ["6", 0]}},
        "3": {
            "class_type": "KSampler",
            "inputs": {
                "seed": seed,
                "steps": steps,
                "cfg": 1.0,
                "sampler_name": "euler",
                "scheduler": "simple",
                "denoise": 1.0,
                "model": ["4", 0],
                "positive": ["6", 0] if is_schnell else ["10", 0],
                "negative": ["7", 0],
                "latent_image": ["5", 0],
            },
        },
        "8": {"class_type": "VAEDecode", "inputs": {"samples": ["3", 0], "vae": ["4", 2]}},
        "9": {"class_type": "SaveImage", "inputs": {"filename_prefix": "wenjianlu_flux", "images": ["8", 0]}},
    }
    if not is_schnell:
        workflow["10"] = {
            "class_type": "FluxGuidance",
            "inputs": {"guidance": guidance, "conditioning": ["6", 0]},
        }
    return workflow


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--server", default="http://127.0.0.1:8188")
    parser.add_argument("--model", default="flux1-dev-fp8.safetensors")
    parser.add_argument("--manifest", default="tools/flux/prompts_act1.json")
    parser.add_argument("--steps", type=int, default=20)
    parser.add_argument("--seed", type=int, default=202606)
    parser.add_argument("--overwrite", action="store_true")
    parser.add_argument("--only", default="", help="Comma-separated filename stems to generate (e.g. hero_wuxia_wanderer,bg_temple_hub)")
    args = parser.parse_args()

    only_set = {s.strip() for s in args.only.split(",") if s.strip()} if args.only else set()

    manifest = json.loads(Path(args.manifest).read_text(encoding="utf-8"))
    style_lock = manifest["styleLock"]
    steps = 4 if "schnell" in args.model.lower() else args.steps
    cfg = 1.0 if "schnell" in args.model.lower() else 3.5

    for idx, item in enumerate(manifest["assets"]):
        out_path = Path(item["output"])
        if only_set and out_path.stem not in only_set:
            continue
        if out_path.exists() and not args.overwrite:
            print(f"[Skip] {out_path} already exists")
            continue

        full_prompt = f"{item['prompt']}, {style_lock}"
        wf = build_flux_workflow(args.model, full_prompt, item["width"], item["height"], args.seed + idx, steps, cfg)
        res = post_json(f"{args.server}/prompt", {"prompt": wf})
        prompt_id = res["prompt_id"]
        print(f"[Queue] {out_path.name} -> {prompt_id}")

        while True:
            hist = get_json(f"{args.server}/history/{prompt_id}")
            if prompt_id in hist:
                outputs = hist[prompt_id]["outputs"]["9"]["images"][0]
                img_url = f"{args.server}/view?filename={outputs['filename']}&subfolder={outputs.get('subfolder','')}&type={outputs.get('type','output')}"
                out_path.parent.mkdir(parents=True, exist_ok=True)
                with urllib.request.urlopen(img_url, timeout=60) as r:
                    out_path.write_bytes(r.read())
                print(f"[Saved] {out_path}")
                break
            time.sleep(0.6)


if __name__ == "__main__":
    main()
