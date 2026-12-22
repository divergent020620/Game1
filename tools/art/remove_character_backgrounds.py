"""
Batch AI background removal for WenJianLu character & enemy portraits using local BriaRMBG-1.4 on RTX 4090 CUDA.
Outputs true transparent RGBA PNG cutouts tightly cropped to foreground alpha bounds,
with floating corner stamps removed and right-facing enemies optionally flipped left toward the hero.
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

# Enemies whose generated portrait faces right and should be flipped to face left toward the hero
FLIP_LEFT_STEMS = {
    "enemy_01_sword_boy",
    "enemy_02_gatekeeper",
}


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
    """Drop tiny disconnected corner seal stamps while preserving hair/weapons/limbs."""
    h, w = alpha.shape
    mask = alpha >= threshold
    visited = np.zeros((h, w), dtype=np.bool_)
    components = []

    # Downsample 2x for fast pure-Python BFS flood fill on 1024px portraits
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
    # Upsample keep mask back to full resolution with slight dilation
    keep_img = Image.fromarray((keep_small.astype(np.uint8) * 255)).resize((w, h), Image.NEAREST)
    keep_full = np.array(keep_img) > 0
    cleaned = alpha.copy()
    cleaned[~keep_full] = 0
    return cleaned


@torch.no_grad()
def remove_bg_image(net, device: torch.device, src_path: Path, dst_path: Path, flip_h: bool = False) -> None:
    BACKUP_DIR.mkdir(parents=True, exist_ok=True)
    backup_path = BACKUP_DIR / src_path.name
    if not backup_path.exists():
        shutil.copy2(src_path, backup_path)

    img = Image.open(src_path).convert("RGB")
    orig_w, orig_h = img.size

    # BriaRMBG expects 1024x1024 normalized [-0.5, 0.5]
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

    # Clean faint paper haze while keeping soft anti-aliased edges
    alpha = np.where(alpha < 24, 0, np.where(alpha < 64, ((alpha - 24) * 255 // 40), alpha)).astype(np.uint8)
    alpha = keep_main_components(alpha, threshold=40, min_ratio=0.025)

    rgba = np.dstack([np.array(img, dtype=np.uint8), alpha])
    out = Image.fromarray(rgba, mode="RGBA")

    # Tightly crop to foreground alpha bbox with modest padding
    ys, xs = np.where(alpha > 20)
    if len(xs) > 0 and len(ys) > 0:
        pad = 12
        x0 = max(0, int(xs.min()) - pad)
        y0 = max(0, int(ys.min()) - pad)
        x1 = min(orig_w, int(xs.max()) + pad)
        y1 = min(orig_h, int(ys.max()) + pad)
        out = out.crop((x0, y0, x1, y1))

    if flip_h:
        out = out.transpose(Image.FLIP_LEFT_RIGHT)

    out.save(dst_path, format="PNG", optimize=True)
    print(f"[Cutout] {src_path.name} -> {dst_path.name} ({out.size[0]}x{out.size[1]}, flip={flip_h})")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--art-root", default="godot/Assets/Art")
    parser.add_argument("--flip-extra", default="", help="Comma-separated extra stems to horizontally flip")
    args = parser.parse_args()

    flip_set = set(FLIP_LEFT_STEMS)
    if args.flip_extra:
        flip_set.update(s.strip() for s in args.flip_extra.split(",") if s.strip())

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

    for folder, stem in targets:
        base_dir = art_root / folder
        png_path = base_dir / f"{stem}.png"
        jpg_path = base_dir / f"{stem}.jpg"
        src = png_path if png_path.exists() else (jpg_path if jpg_path.exists() else None)
        if src is None:
            print(f"[Skip] Missing {folder}/{stem}")
            continue
        remove_bg_image(net, device, src, png_path, flip_h=(stem in flip_set))


if __name__ == "__main__":
    main()
