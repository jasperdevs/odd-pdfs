import { LOGO } from "./shapes";

const BRAND = "#c2141b", WHITE = "#fff";

function sticker(size: number, color: string, logo: string) {
  const canvas = document.createElement("canvas");
  canvas.width = canvas.height = size;
  const g = canvas.getContext("2d")!;
  const disc = (r: number, fill: string) => {
    g.beginPath();
    g.arc(size / 2, size / 2, size * r, 0, Math.PI * 2);
    g.fillStyle = fill;
    g.fill();
  };
  // White around it like a cut out sticker, and a thin red line so two white ones stay apart.
  disc(0.5, BRAND);
  disc(0.488, WHITE);
  disc(0.445, color);
  g.setTransform(size / 730, 0, 0, size / 730, size / 2, size / 2);
  g.translate(-256, -256);
  g.fillStyle = logo;
  g.fill(new Path2D(LOGO), "evenodd");
  return canvas;
}

/** The logo as a round sticker this many pixels wide, white on red twice as often as the other way around. */
export function makeStickers(size: number) {
  const red = sticker(size, BRAND, WHITE);
  return [red, sticker(size, WHITE, BRAND), red];
}
