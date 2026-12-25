/// <reference types="vite/client" />

/** Every post of the blog without its text, the newest first. vite.config.ts makes this and the modules of the posts. */
declare module "virtual:posts" {
  const posts: import("./data/blog").About[];
  export default posts;
}

/** The real pictures in public/pictures: their names, and their files. */
declare module "virtual:pictures" {
  const files: Record<string, string | undefined>;
  export default files;
}
