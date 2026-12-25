/// <reference types="vite/client" />

/** Every post of the blog without its text, the newest first. vite.config.ts makes this and the modules of the posts. */
declare module "virtual:posts" {
  const posts: import("./data/blog").About[];
  export default posts;
}

/** The real pictures in public/pictures: their names, and their files. */

/** Measured times next to other apps, the app itself first. From docs-internal/SPEED.md. */
declare module "virtual:speed" {
  const speed: { what: string; runs: { name: string; ms: number }[]; how: string }[];
  export default speed;
}
