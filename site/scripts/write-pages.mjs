// Gives every page in every language its own address, like /de/downloads/, with its own title and description, so links
// and search results open there. Also writes the text of the page into it, because search engines and AI
// assistants often do not run the script that draws the page, and 404.html, llms.txt, robots.txt and sitemap.xml.
import { mkdir, readdir, readFile, writeFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { base, checkPosts, dateText, questionsIn, readPosts, site } from "./blog.mjs";

const scriptDir = path.dirname(fileURLToPath(import.meta.url));
const outDir = path.resolve(scriptDir, "../dist");
const i18nDir = path.resolve(scriptDir, "../src/i18n");
const rightToLeft = ["ar", "he"];

const readJson = async (file) => JSON.parse(await readFile(path.join(i18nDir, file), "utf8"));
const en = await readJson("en.json");
const languages = await readJson("languages.json");
const strings = { en };
for (const { code } of languages) {
  if (code !== "en") strings[code] = await readJson(`locales/${code}.json`);
}

const { apps, rows, notes, checked } = JSON.parse(await readFile(path.resolve(scriptDir, "../src/data/comparison.json"), "utf8"));
const commands = JSON.parse(await readFile(path.resolve(scriptDir, "../src/data/commands.json"), "utf8"));
const { released } = JSON.parse(await readFile(path.resolve(scriptDir, "../src/data/release.json"), "utf8"));
const repo = "https://github.com/jasperdevs/odd-pdfs";
const posts = await readPosts();
await checkPosts(posts);
const newest = `${repo}/releases/latest/download/App-OddPDFs-`;
const downloads = [["Windows", "Setup-x64.exe"], ["Windows on Arm", "Setup-arm64.exe"], ["Mac with Apple silicon", "Mac-arm64.dmg"], ["Mac with Intel", "Mac-x64.dmg"], ["Linux", "Linux-x64.AppImage"], ["Linux on Arm", "Linux-arm64.AppImage"]].map(([name, file]) => [name, newest + file]);
const escape = (text) => text.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");

/** What the home page says, in the order it says it. */
function contents(s) {
  const pairs = (keys, first, second) => keys.map((key) => [s[key + first], s[key + second]]);
  const keysOf = (start, end) => Object.keys(en).filter((key) => key.startsWith(start) && key.endsWith(end)).map((key) => key.slice(0, -end.length));
  return {
    features: pairs(keysOf("f.", ".t"), ".t", ".d"),
    facts: pairs(keysOf("fact.", ".t"), ".t", ".d"),
    questions: pairs(keysOf("q.", ".q").filter((key) => key !== (released ? "q.out" : "q.warning")), ".q", ".a").map(([q, a]) => [q, a.replace(/[[\]]/g, "")]),
    missing: pairs(keysOf("not.", ".t").filter((key) => key !== "not"), ".t", ".d"),
    comparison: rows.map(([feature, ...cells]) => [s[feature], ...cells.map(([mark, note]) => [mark && s[`c.${mark}`], note && (s[note] ?? note)].filter(Boolean).join(": "))]),
  };
}

function asTable(s) {
  const row = (cells, tag) => `<tr>${cells.map((cell) => `<${tag}>${escape(cell)}</${tag}>`).join("")}</tr>`;
  return `<table>${row(["", ...apps], "th")}${contents(s).comparison.map((cells) => row(cells, "td")).join("")}</table>`;
}

function asHtml(s) {
  const { features, facts, questions, missing } = contents(s);
  const list = (items) => `<dl>${items.map(([a, b]) => `<dt>${escape(a)}</dt><dd>${escape(b)}</dd>`).join("")}</dl>`;
  return `<h1>OddPDFs: ${escape(s["home.tagline"])}</h1><p>${escape(s["home.desc"])} ${escape(s["home.four"])} ${released ? "" : escape(s["home.soonButton"]) + "."}</p>`
    + `<p>${released ? `<a href="${repo}/releases/latest">${escape(s["home.download"])}</a> ` : ""}<a href="${repo}">GitHub</a></p>`
    + `<h2>${escape(s["home.everything"])}</h2>${list(features)}<h2>${escape(s["not.t"])}</h2>${list(missing)}<h2>${escape(s["home.good"])}</h2>${list(facts)}`
    + `<h2>${escape(s["cli.t"])}</h2><p>${escape(s["cli.d"])}</p>${commands.map(({ id, line }) => `<p>${escape(s[`cli.${id}`])}</p><pre><code>${escape(line)}</code></pre>`).join("")}<p><a href="${repo}/blob/main/docs/COMMANDS.md">${escape(s["cli.all"])}</a></p>`
    + `<h2>${escape(s["home.compare"])}</h2>${asTable(s)}<p>${escape(s["home.compareNote"])} ${released ? "" : escape(s["home.compareSoon"])}</p>`
    + `<h2>${escape(s["home.questions"])}</h2>${list(questions)}`;
}

/** Every page: its address, and what it says in a language. */
const paragraphs = (texts) => texts.map((text) => `<p>${escape(text.replace(/[[\]]/g, ""))}</p>`).join("");
const pages = [
  { path: "", title: (s) => s["meta.title"], about: (s) => s["meta.desc"], text: asHtml },
  {
    path: "downloads/", title: (s) => `${s["nav.downloads"]} - OddPDFs`, about: (s) => `${s[released ? "dl.intro" : "dl.introSoon"]} ${s["home.desc"]}`,
    text: (s) => `<h1>${escape(s["nav.downloads"])}</h1>${paragraphs([s[released ? "dl.intro" : "dl.introSoon"], ...(released ? [] : [s["dl.soon.d"]]), s["dl.windows"], s["dl.mac"], s["dl.linux"]])}`
      + (released ? `<ul>${downloads.map(([name, url]) => `<li><a href="${url}">${name}</a></li>`).join("")}</ul>` : `<p><a href="${repo}">GitHub</a></p>`)
      + `<h2>${escape(s["dl.first"])}</h2>${paragraphs([s[released ? "dl.firstWhy" : "dl.firstWhySoon"]])}${["w", "m", "l"].map((system) => `<ol>${[1, 2, 3].map((n) => `<li>${escape(s[`dl.${system}.${n}`])}</li>`).join("")}</ol>`).join("")}`,
  },
  {
    path: "compare/", title: (s) => `${s["nav.compare"]} - OddPDFs`, about: (s) => s["cp.intro"],
    text: (s) => `<h1>${escape(s["nav.compare"])}</h1>${paragraphs([s["cp.intro"]])}${asTable(s)}${paragraphs([s["home.compareNote"], ...(released ? [] : [s["home.compareSoon"]])])}`
      + notes.map(({ app, text, sources }) => `<h2>${escape(app)}</h2>${paragraphs([text])}<p>${sources.map(([name, url]) => `<a href="${url}">${escape(name)}</a>`).join(", ")}</p>`).join(""),
  },
  {
    path: "donate/", title: (s) => `${s["nav.donate"]} - OddPDFs`, about: (s) => s["dn.intro"],
    text: (s) => `<h1>${escape(s["nav.donate"])}</h1>${paragraphs([s["dn.intro"], s["dn.kofi.d"], s["dn.paypal.d"], s["dn.star.d"]])}`,
  },
  {
    path: "privacy/", title: (s) => `${s["foot.privacy"]} - OddPDFs`, about: (s) => s["pv.intro"],
    text: (s) => `<h1>${escape(s["foot.privacy"])}</h1>${paragraphs([s["pv.intro"]])}`
      + Object.keys(en).filter((key) => /^pv\.\w+\./.test(key)).map((key) => key.endsWith(".t") ? `<h2>${escape(s[key])}</h2>` : paragraphs([s[key]])).join(""),
  },
];

// English is at / and not at /en/ too, or search engines see the same page twice and split what they know about it.
const address = (code, page) => `${site}${code === "en" ? "" : `${code.toLowerCase()}/`}${page}`;

/** What the app is, in a form that search engines read. */
function structured(code) {
  const s = strings[code];
  const { features, questions } = contents(s);
  return {
    "@context": "https://schema.org",
    "@graph": [
      { "@type": "WebSite", "@id": `${site}#website`, name: "OddPDFs", url: site, inLanguage: languages.map((language) => language.code) },
      {
        "@type": "SoftwareApplication", "@id": `${site}#app`, name: "OddPDFs", url: address(code, ""), inLanguage: code, description: s["meta.desc"],
        applicationCategory: "UtilitiesApplication", operatingSystem: "Windows 10, Windows 11, macOS, Linux",
        ...(released && { downloadUrl: `${site}downloads/` }), license: "https://www.gnu.org/licenses/gpl-3.0.html",
        isAccessibleForFree: true, offers: { "@type": "Offer", price: "0", priceCurrency: "USD", ...(!released && { availability: "https://schema.org/PreOrder" }) },
        image: `${site}assets/site/icon-512.png`,
        featureList: features.map(([name]) => name), sameAs: [repo], author: { "@type": "Person", name: "jasperdevs", url: "https://github.com/jasperdevs" },
      },
      { "@type": "FAQPage", "@id": `${address(code, "")}#questions`, inLanguage: code, mainEntity: questions.map(([name, text]) => ({ "@type": "Question", name, acceptedAnswer: { "@type": "Answer", text } })) },
    ],
  };
}

const indexPath = path.join(outDir, "index.html");
const html = (await readFile(indexPath, "utf8")).replace(/\r\n/g, "\n");
const swap = (text, from, to) => {
  if (!text.includes(from)) throw new Error(`The page has no ${from}`);
  return text.replaceAll(from, () => to);
};
const root = '<div id="root"></div>';
const canonical = `<link rel="canonical" href="${site}" />`;
const openGraphUrl = `<meta property="og:url" content="${site}" />`;
const attribute = (text) => escape(text).replace(/"/g, "&quot;");

// The files of the fonts and of the language are asked for right away, not after the script has found out it needs them.
const built = await readdir(path.join(outDir, "assets"));
const font = built.find((name) => /^onest-latin-wght-normal-.*\.woff2$/.test(name));
const name = built.find((file) => /^Oddface-Regular-.*\.woff2$/.test(file)); // the headings
const systemFont = /const systemFont = \[([^\]]*)\]/.exec(await readFile(path.join(i18nDir, "index.ts"), "utf8"))[1];
function early(code) {
  const words = built.find((name) => name.startsWith(`${code}-`) && /^-[\w-]{8}\.js$/.test(name.slice(code.length)));
  if (code !== "en" && !words) throw new Error(`The site has no file for ${code}`);
  return [
    ...(systemFont.includes(`"${code}"`) ? [] : [name, font]).filter(Boolean).map((file) => `<link rel="preload" href="${base}assets/${file}" as="font" type="font/woff2" crossorigin />`),
    words ? `<link rel="modulepreload" crossorigin href="${base}assets/${words}" />` : "",
  ].filter(Boolean);
}

function write(code, { path: page, title, about, text }) {
  const s = strings[code];
  const alternates = languages.length < 2 ? [] : [
    `<link rel="alternate" hreflang="x-default" href="${address("en", page)}" />`,
    ...languages.map((language) => `<link rel="alternate" hreflang="${language.code}" href="${address(language.code, page)}" />`),
  ];
  let out = swap(html, '<html lang="en" ', `<html lang="${code}"${rightToLeft.includes(code) ? ' dir="rtl"' : ""} `);
  out = swap(out, canonical, [`<link rel="canonical" href="${address(code, page)}" />`, ...alternates, ...early(code)].join("\n    "));
  out = swap(out, openGraphUrl, `<meta property="og:url" content="${address(code, page)}" />`);
  out = swap(out, en["meta.title"], attribute(title(s)));
  out = swap(out, en["meta.desc"], attribute(about(s)));
  out = swap(out, "</head>", `${page ? "" : `  <script type="application/ld+json">${JSON.stringify(structured(code)).replace(/</g, "\\u003c")}</script>\n  `}</head>`);
  return swap(out, root, `${root}\n    <noscript>${text(s)}</noscript>`);
}

const save = async (folder, text) => {
  await mkdir(path.join(outDir, folder), { recursive: true });
  await writeFile(path.join(outDir, folder, "index.html"), text);
};
for (const page of pages) {
  await save(page.path, write("en", page));
  if (languages.length > 1) for (const { code } of languages) await save(`${code.toLowerCase()}/${page.path}`, write(code, page));
}

// The blog is only in English. Its text is in the page itself, where it can be read before the script has drawn the rest.
const blogAbout = "Guides and comparisons about PDFs on Windows, Mac, and Linux.";
const card = ({ about }) => `<article class="post-card"><div><p class="kind">${about.group}</p><h2><a href="${base}blog/${about.slug}/">${escape(about.title)}</a></h2><p>${escape(about.description)}</p><p class="when">${dateText(about.updated)}</p></div></article>`;
function writeEnglish(page, title, about, structure, body) {
  let out = swap(html, canonical, [`<link rel="canonical" href="${site}${page}" />`, `<link rel="alternate" type="application/rss+xml" title="OddPDFs" href="${site}blog/feed.xml" />`, ...early("en")].join("\n    "));
  out = swap(out, openGraphUrl, `<meta property="og:url" content="${site}${page}" />`);
  out = swap(out, en["meta.title"], attribute(title));
  out = swap(out, en["meta.desc"], attribute(about));
  out = swap(out, "</head>", `  <script type="application/ld+json">${JSON.stringify({ "@context": "https://schema.org", "@graph": structure }).replace(/</g, "\\u003c")}</script>\n  </head>`);
  return swap(out, root, `<div id="root"><header class="nav"><div class="wrap"><a class="brand" href="${base}">OddPDFs</a></div></header><main>${body}</main></div>`);
}
const crumbs = (...parts) => ({ "@type": "BreadcrumbList", itemListElement: parts.map(([name, page], i) => ({ "@type": "ListItem", position: i + 1, name, item: `${site}${page}` })) });
const publisher = { "@type": "Organization", name: "OddPDFs", url: site, logo: `${site}assets/site/icon-512.png` };
await save("blog", writeEnglish("blog/", "Blog - OddPDFs", blogAbout,
  [{ "@type": "Blog", name: "OddPDFs blog", url: `${site}blog/`, description: blogAbout, publisher, blogPost: posts.map(({ about }) => ({ "@type": "BlogPosting", headline: about.title, url: `${site}blog/${about.slug}/`, datePublished: about.date })) }, crumbs(["OddPDFs", ""], ["Blog", "blog/"])],
  `<div class="wrap blog"><header class="blog-header"><h1>Blog</h1><p>${blogAbout}</p></header><div class="posts">${posts.map(card).join("")}</div></div>`));
for (const { about, html: text } of posts) {
  const page = `blog/${about.slug}/`, asked = questionsIn(text);
  await save(`blog/${about.slug}`, writeEnglish(page, `${about.title} - OddPDFs`, about.description, [
    { "@type": "BlogPosting", headline: about.title, description: about.description, url: `${site}${page}`, mainEntityOfPage: `${site}${page}`, datePublished: about.date, dateModified: about.updated, inLanguage: "en", image: `${site}assets/site/social.png`, author: publisher, publisher },
    crumbs(["OddPDFs", ""], ["Blog", "blog/"], [about.title, page]),
    ...(asked.length ? [{ "@type": "FAQPage", mainEntity: asked.map(([name, answer]) => ({ "@type": "Question", name, acceptedAnswer: { "@type": "Answer", text: answer } })) }] : []),
  ], `<article class="wrap post"><header class="post-header"><p class="kind"><a href="${base}blog/">Blog</a> / ${about.group}</p><h1>${escape(about.title)}</h1><p class="intro">${escape(about.description)}</p><p class="by">OddPDFs<span>${dateText(about.updated)}</span><span>${about.minutes} min read</span></p></header><div class="post-text"><div class="part">${text.replace(/<figure[^>]*><\/figure>/g, "")}</div></div></article>`));
}
await writeFile(path.join(outDir, "blog/feed.xml"), `<?xml version="1.0" encoding="UTF-8"?>
<rss version="2.0" xmlns:atom="http://www.w3.org/2005/Atom"><channel>
<title>OddPDFs blog</title><link>${site}blog/</link><description>${blogAbout}</description><language>en</language>
<atom:link href="${site}blog/feed.xml" rel="self" type="application/rss+xml" />
${posts.map(({ about }) => `<item><title>${escape(about.title)}</title><link>${site}blog/${about.slug}/</link><guid>${site}blog/${about.slug}/</guid><pubDate>${new Date(`${about.date}T12:00:00Z`).toUTCString()}</pubDate><description>${escape(about.description)}</description></item>`).join("\n")}
</channel></rss>
`);

// An address that does not exist: the site itself says so, and search engines leave it out.
const lost = swap(swap(html, canonical, '<meta name="robots" content="noindex" />'), en["meta.title"], "404 - OddPDFs");
await writeFile(path.join(outDir, "404.html"), swap(lost, root, `${root}\n    <noscript><p>${escape(en["nf.text"])} <a href="${base}">${escape(en["nf.back"])}</a></p></noscript>`));

const { features, facts, questions, comparison, missing } = contents(en);
const items = (list) => list.map(([a, b]) => `- **${a}**: ${b}`).join("\n");
await writeFile(path.join(outDir, "llms.txt"), `# OddPDFs

> OddPDFs is a free, open-source PDF app for Windows, macOS, and Linux. ${en["home.desc"]}${released ? "" : " It is not out yet: there is nothing to download so far, and what is below is what the first version does."}

- [Website](${site})
- [Downloads](${site}downloads/)${released ? `\n- Newest version: ${downloads.map(([name, url]) => `[${name}](${url})`).join(", ")}` : ""}
- [Compared with other apps](${site}compare/)
- [Privacy](${site}privacy/)
- [Blog](${site}blog/)
- [Source code, GPL-3.0](${repo})

## Features

${items(features)}

## What it doesn't do

${items(missing)}

## Good to know

${items(facts)}

## ${en["cli.t"]}

${en["cli.d"]} The command comes with every download.

${commands.map(({ id, line }) => `${en[`cli.${id}`]}:\n\n    ${line}`).join("\n\n")}

- [${en["cli.all"]}](${repo}/blob/main/docs/COMMANDS.md)

## Compared with ${apps.slice(1).join(", ")} (checked on ${dateText(checked)})

| | ${apps.join(" | ")} |
|${" --- |".repeat(apps.length + 1)}
${comparison.map((cells) => `| ${cells.join(" | ")} |`).join("\n")}

## Guides and comparisons

${posts.map(({ about }) => `- [${about.title}](${site}blog/${about.slug}/): ${about.description}`).join("\n")}

## Questions

${questions.map(([q, a]) => `### ${q}\n\n${a}`).join("\n\n")}
`);
await writeFile(path.join(outDir, "robots.txt"), `User-agent: *\nAllow: /\n\nSitemap: ${site}sitemap.xml\n`);
await writeFile(path.join(outDir, "sitemap.xml"), `<?xml version="1.0" encoding="UTF-8"?>
<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">
${pages.flatMap((page) => languages.map(({ code }) => address(code, page.path))).map((url) => `  <url><loc>${url}</loc></url>`).join("\n")}
  <url><loc>${site}blog/</loc></url>
${posts.map(({ about }) => `  <url><loc>${site}blog/${about.slug}/</loc><lastmod>${about.updated}</lastmod></url>`).join("\n")}
</urlset>
`);
