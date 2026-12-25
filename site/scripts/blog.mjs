// Reads the posts of the blog, which are Markdown files in src/blog. The site (through vite.config.ts) and the pages for
// search engines (write-pages.mjs) both get them from here.
import { readFileSync } from "node:fs";
import { readdir, readFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { Marked } from "marked";

export const blogDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../src/blog");
/** Where the site is, from site.json, and the part of it after the domain, like /odd-pdfs/. */
export const { address: site } = JSON.parse(readFileSync(path.resolve(blogDir, "../../site.json"), "utf8"));
export const base = new URL(site).pathname;
const escape = (text) => text.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");
const plain = (html) => html.replace(/<[^>]+>/g, "").replace(/&amp;/g, "&").replace(/&lt;/g, "<").replace(/&gt;/g, ">").replace(/&quot;/g, '"').replace(/&#39;/g, "'").replace(/\s+/g, " ").trim();
const idOf = (text) => plain(text).toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, "");

const marked = new Marked({
  extensions: [{
    // [[Ctrl+S]] is keys to press.
    name: "keys", level: "inline",
    start: (text) => text.indexOf("[["),
    tokenizer(text) {
      const found = /^\[\[([^\]]+)\]\]/.exec(text);
      if (found) return { type: "keys", raw: found[0], keys: found[1].split("+") };
    },
    renderer: ({ keys }) => `<span class="press">${keys.map((key) => `<kbd>${escape(key)}</kbd>`).join("+")}</span>`,
  }],
  renderer: {
    heading({ tokens, depth }) {
      const text = this.parser.parseInline(tokens);
      return `<h${depth} id="${idOf(text)}">${text}</h${depth}>\n`;
    },
    // ![What it shows](sign) is one of the site's pictures (public/pictures). The page of the post draws it.
    image: ({ href, text }) => `<figure data-picture="${href}" data-about="${escape(text)}"></figure>`,
    link({ href, tokens }) {
      const outside = /^https?:/.test(href) ? ' target="_blank" rel="noopener noreferrer"' : "";
      return `<a href="${href.startsWith("/") ? base + href.slice(1) : href}"${outside}>${this.parser.parseInline(tokens)}</a>`;
    },
  },
  hooks: { postprocess: (html) => html.replace(/<p>(<figure[^>]*><\/figure>)<\/p>/g, "$1").replace(/<table>/g, '<div class="wide"><table>').replace(/<\/table>/g, "</table></div>").replace(/<h2 id="sources">[\s\S]*$/, (part) => `<footer class="sources">${part}</footer>`) },
});

/** What is above the text: "title: ...", one on a line between two ---. "order" is for posts of the same day. */
export function readPost(slug, file) {
  const [, head, body] = /^---\n([\s\S]*?)\n---\n([\s\S]*)$/.exec(file.replace(/\r\n/g, "\n")) ?? [];
  if (!head) throw new Error(`${slug} has nothing above its text`);
  const { title, description, date, updated = date, order = "99", group, picture } = Object.fromEntries(head.split("\n").map((line) => [line.slice(0, line.indexOf(":")), line.slice(line.indexOf(":") + 1).trim()]));
  for (const [name, value] of Object.entries({ title, description, date, group, picture })) if (!value) throw new Error(`${slug} has no ${name}`);
  const html = marked.parse(body);
  const minutes = Math.max(1, Math.round(plain(html).split(" ").length / 220));
  return { about: { slug, title, description, date, updated, group, picture, minutes }, order: Number(order), html };
}

/** The questions with their answers under "Questions", for search engines. */
export function questionsIn(html) {
  const part = /<h2 id="questions">[\s\S]*?(?=<h2|$)/.exec(html)?.[0] ?? "";
  return [...part.matchAll(/<h3[^>]*>(.*?)<\/h3>([\s\S]*?)(?=<h3|$)/g)].map(([, question, answer]) => [plain(question), plain(answer)]);
}

/** Every post, the newest first. */
export async function readPosts() {
  const files = (await readdir(blogDir)).filter((name) => name.endsWith(".md")).sort();
  const posts = await Promise.all(files.map(async (name) => readPost(name.slice(0, -3), await readFile(path.join(blogDir, name), "utf8"))));
  return posts.sort((a, b) => b.about.date.localeCompare(a.about.date) || a.order - b.order || a.about.title.localeCompare(b.about.title));
}

/** What is wrong with the posts and the features: links and pictures that are not there, and a long dash, which we don't write. */
export async function checkPosts(posts) {
  const pictures = new Set(["all-three", ...(await readdir(path.resolve(blogDir, "../../public/pictures"))).map((name) => path.parse(name).name)]);
  const features = await readFile(path.resolve(blogDir, "../data/features.ts"), "utf8");
  const wrong = [...features.matchAll(/features: \[([^\]]*)\]/g)].flatMap((group) => [...group[1].matchAll(/"([^"]+)"/g)]).filter(([, id]) => !pictures.has(id)).map(([, id]) => `The feature ${id} has no picture`);
  for (const { about, html } of posts) {
    for (const [, page] of html.matchAll(/href="(\/[^"#]*)/g)) {
      const known = ["", "downloads/", "compare/", "privacy/", "donate/", "blog/", ...posts.map((post) => `blog/${post.about.slug}/`)];
      if (!known.some((name) => page === base + name)) wrong.push(`${about.slug} links to ${page}, which is not there`);
    }
    for (const id of [about.picture, ...[...html.matchAll(/data-picture="([^"]*)"/g)].map((found) => found[1])]) if (!pictures.has(id)) wrong.push(`${about.slug} has no picture ${id}`);
    if (!["Guides", "Comparisons"].includes(about.group)) wrong.push(`${about.slug} is in no group`);
    if (about.description.length > 160) wrong.push(`${about.slug} has a description of ${about.description.length} characters`);
    if (/\u2014/.test(html + about.title + about.description)) wrong.push(`${about.slug} has a long dash`);
  }
  if (wrong.length) throw new Error(wrong.join("\n"));
}

export const dateText = (date) => new Date(`${date}T12:00:00Z`).toLocaleDateString("en-US", { year: "numeric", month: "long", day: "numeric", timeZone: "UTC" });
