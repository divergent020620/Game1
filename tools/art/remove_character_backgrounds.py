"""
Batch AI background removal for WenJianLu character & enemy portraits using local BriaRMBG-1.4 on RTX 4090 CUDA.
Outputs true transparent RGBA PNG cutouts tightly cropped to foreground alpha bounds,
with floating corner stamps removed, optional horizontal flip, and SHARED UNION BOUNDING BOX alignment
when both <stem>.png and <stem>_eldritch.png exist (so Godot's 5-stage ink-erosion shader aligns pixel-for-pixel!).
"""
import argparse
import shutil
import sys
from collections import deque
from pathlib import Path

import numpy as np
import torch
import torch.nn.functional as F
from PIL import Image

RMBG_DIR = Path(r"C:\AI\ComfyUI\models\rmbg14")
BACKUP_DIR = Path(r"C:\AI\ComfyUI\raw_backups")


def load_rmbg_model(device: torch.device):
    sys.path.insert(0, str(RMBG_DIR.parent))
    from rmbg14.briarmbg import BriaRMBG

    net = BriaRMBG()
    state = torch.load(str(RMBG_DIR / "model.pth"), map_location=device, weights_only=True)
    net.load_state_dict(state)
    net.to(device)
    net.eval()
    return net


def keep_main_components(alpha: np.ndarray, threshold: int = 40, min_ratio: float = 0.025) -> np.ndarray:
    """Drop tiny disconnected corner seal stamps while preserving hair/weapons/limbs/tendrils."""
    h, w = alpha.shape
    mask = alpha >= threshold
    sh, sw = h // 2, w // 2
    smask = mask[::2, ::2]
    svis = np.zeros((sh, sw), dtype=np.bool_)
    labels = np.zeros((sh, sw), dtype=np.int32)
    comp_sizes = []
    cid = 0

    for y in range(sh):
        for x in range(sw):
            if smask[y, x] and not svis[y, x]:
                cid += 1
                q = deque([(y, x)])
                svis[y, x] = True
                labels[y, x] = cid
                count = 0
                while q:
                    cy, cx = q.popleft()
                    count += 1
                    for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
                        if 0 <= ny < sh and 0 <= nx < sw and smask[ny, nx] and not svis[ny, nx]:
                            svis[ny, nx] = True
                            labels[ny, nx] = cid
                            q.append((ny, nx))
                comp_sizes.append((cid, count))

    if not comp_sizes:
        return alpha

    max_size = max(c[1] for c in comp_sizes)
    keep_ids = {c_id for c_id, sz in comp_sizes if sz >= max_size * min_ratio}
    keep_small = np.isin(labels, list(keep_ids))
    keep_img = Image.fromarray((keep_small.astype(np.uint8) * 255)).resize((w, h), Image.NEAREST)
    keep_full = np.array(keep_img) > 0
    cleaned = alpha.copy()
    cleaned[~keep_full] = 0
    return cleaned


@torch.no_grad()
def predict_alpha(net, device: torch.device, img: Image.Image) -> np.ndarray:
    orig_w, orig_h = img.size
    inp = img.resize((1024, 1024), Image.BILINEAR)
    arr = np.array(inp, dtype=np.float32) / 255.0
    tensor = torch.from_numpy(arr).permute(2, 0, 1).unsqueeze(0).to(device)
    tensor = (tensor - 0.5) / 1.0

    preds = net(tensor)
    pred = preds[0][0]
    pred = F.interpolate(pred, size=(orig_h, orig_w), mode="bilinear", align_corners=False)
    ma = pred.max()
    mi = pred.min()
    pred = (pred - mi) / (ma - mi + 1e-6)
    alpha = (pred.squeeze().cpu().numpy() * 255.0).clip(0, 255).astype(np.uint8)
    alpha = np.where(alpha < 24, 0, np.where(alpha < 64, ((alpha - 24) * 255 // 40), alpha)).astype(np.uint8)
    alpha = keep_main_components(alpha, threshold=40, min_ratio=0.020)
    return alpha


def compute_bbox(alpha: np.ndarray, pad: int = 12) -> tuple[int, int, int, int]:
    h, w = alpha.shape
    ys, xs = np.where(alpha > 20)
    if len(xs) == 0 or len(ys) == 0:
        return (0, 0, w, h)
    return (
        max(0, int(xs.min()) - pad),
        max(0, int(ys.min()) - pad),
        min(w, int(xs.max()) + pad),
        min(h, int(ys.max()) + pad),
    )


def save_cutout(img: Image.Image, alpha: np.ndarray, bbox: tuple[int, int, int, int], dst_path: Path, flip_h: bool) -> None:
    rgba = np.dstack([np.array(img, dtype=np.uint8), alpha])
    out = Image.fromarray(rgba, mode="RGBA").crop(bbox)
    if flip_h:
        out = out.transpose(Image.FLIP_LEFT_RIGHT)
    out.save(dst_path, format="PNG", optimize=True)
    print(f"[Cutout] -> {dst_path.name} ({out.size[0]}x{out.size[1]}, flip={flip_h})")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--art-root", default="godot/Assets/Art")
    parser.add_argument("--only", default="", help="Comma-separated stems to process (empty = all)")
    parser.add_argument("--flip", default="", help="Comma-separated stems to horizontally flip")
    args = parser.parse_args()

    only_set = {s.strip() for s in args.only.split(",") if s.strip()} if args.only else set()
    flip_set = {s.strip() for s in args.flip.split(",") if s.strip()} if args.flip else set()

    art_root = Path(args.art_root)
    targets = [
        ("Characters", "hero_wuxia_wanderer"),
        ("Enemies", "enemy_01_sword_boy"),
        ("Enemies", "enemy_02_gatekeeper"),
        ("Enemies", "enemy_03_sweeper"),
        ("Enemies", "enemy_04_wooden_puppet"),
        ("Enemies", "enemy_05_scribe_left"),
        ("Enemies", "enemy_05_scribe_right"),
        ("Enemies", "enemy_06_discipline_elder"),
        ("Enemies", "enemy_07_alchemy_nun"),
        ("Enemies", "boss_08_qingfeng"),
        ("Enemies", "boss_09_xuanjizi"),
    ]

    device = torch.device("cuda" if torch.cuda.is_available() else "cpu")
    print(f"[RMBG-1.4] Loading model on {device}...")
    net = load_rmbg_model(device)
    BACKUP_DIR.mkdir(parents=True, exist_ok=True)

    for folder, stem in targets:
        if only_set and stem not in only_set:
            continue

        base_dir = art_root / folder
        png_path = base_dir / f"{stem}.png"
        jpg_path = base_dir / f"{stem}.jpg"
        eld_path = base_dir / f"{stem}_eldritch.png"

        src = png_path if png_path.exists() else (jpg_path if jpg_path.exists() else None)
        if src is None:
            print(f"[Skip] Missing {folder}/{stem}")
            continue

        img_norm = Image.open(src).convert("RGB")
        alpha_norm = predict_alpha(net, device, img_norm)
        flip_h = stem in flip_set

        if eld_path.exists():
            img_eld = Image.open(eld_path).convert("RGB")
            if img_eld.size != img_norm.size:
                img_eld = img_eld.resize(img_norm.size, Image.BICUBIC)
            alpha_eld = predict_alpha(net, device, img_eld)
            union_alpha = np.maximum(alpha_norm, alpha_eld)
            shared_bbox = compute_bbox(union_alpha, pad=12)
            save_cutout(img_norm, alpha_norm, shared_bbox, png_path, flip_h=flip_h)
            save_cutout(img_eld, alpha_eld, shared_bbox, eld_path, flip_h=flip_h)
        else:
            bbox = compute_bbox(alpha_norm, pad=12)
            save_cutout(img_norm, alpha_norm, bbox, png_path, flip_h=flip_h)


if __name__ == "__main__":
    main()
