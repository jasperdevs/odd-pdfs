import { defineConfig, type Plugin } from "vite";
import react from "@vitejs/plugin-react";
import path from "path";
import { readdirSync, readFileSync } from "node:fs";
import { readFile } from "node:fs/promises";
import { blogDir, readPost, readPosts } from "./scripts/blog.mjs";

/** Where the site is. To move it to a domain, change site.json, and nothing else here. */
const { address } = JSON.parse(readFileSync(path.resolve(__dirname, "site.json"), "utf8")) as { address: string };
const picturesDir = path.resolve(__dirname, "public/pictures");

/** A post is a module with its text as HTML, and "virtual:posts" lists all of them without their texts. */
const blog: Plugin = {
  name: "blog",
  resolveId: (id) => (id === "virtual:posts" ? "\0posts" : undefined),
  async load(id) {
    if (id === "\0posts") return `export default ${JSON.stringify((await readPosts()).map((post) => post.about))}`;
    if (!id.endsWith(".md")) return;
    this.addWatchFile(id);
    const { html } = readPost(path.basename(id, ".md"), await readFile(id, "utf8"));
    return `export default ${JSON.stringify({ html })}`;
  },
  hotUpdate({ file, server }) {
    if (!path.resolve(file).startsWith(blogDir)) return;
    const list = server.moduleGraph.getModuleById("\0posts");
    if (list) server.moduleGraph.invalidateModule(list);
    this.environment.hot.send({ type: "full-reload" });
  },
};

/** "virtual:pictures" lists the real pictures in public/pictures, by name. The others are drawn (see PICTURES.md). */
const pictures: Plugin = {
  name: "pictures",
  resolveId: (id) => (id === "virtual:pictures" ? "\0pictures" : undefined),
  load(id) {
    if (id !== "\0pictures") return;
    const files = readdirSync(picturesDir).filter((name) => /\.(webp|png|jpg|gif)$/.test(name));
    return `export default ${JSON.stringify(Object.fromEntries(files.map((name) => [path.parse(name).name, name])))}`;
  },
};

const place: Plugin = { name: "address", transformIndexHtml: (html) => html.replaceAll("%ADDRESS%", address) };

export default defineConfig({
  plugins: [blog, pictures, place, react()],
  base: new URL(address).pathname,
  build: {
    outDir: "dist",
    rollupOptions: {
      output: {
        manualChunks(id) {
          if (!id.includes("node_modules")) return;
          if (id.includes("react") || id.includes("react-dom") || id.includes("react-router")) {
            return "react";
          }
          return "vendor";
        },
      },
    },
  },
});
