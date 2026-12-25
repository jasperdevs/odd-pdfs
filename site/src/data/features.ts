import { t, type Key } from "../i18n";

/** Each has a picture with its id as the name (components/Pictures.tsx), and two texts: f.id.t and f.id.d. */
export const featureGroups: { name: Key; features: string[] }[] = [
  { name: "g.read", features: ["tabs", "search", "contents", "dark-pages", "remembers", "two-pages", "compare", "full-screen", "read-aloud"] },
  { name: "g.pages", features: ["reorder", "merge", "split", "turn", "insert", "extract", "crop", "page-numbers"] },
  { name: "g.write", features: ["change-text", "highlight", "draw", "text", "stamps", "notes", "forms", "sign"] },
  { name: "g.protect", features: ["black-out", "password", "signed", "scripts"] },
  { name: "g.change", features: ["smaller", "scans", "to-word", "pictures-to-pdf", "pdf-to-pictures", "print"] },
];

export const highlights = ["black-out", "sign", "reorder", "smaller", "scans"];

/** How long the slideshow stays on one, in milliseconds. The pictures start over after six seconds. */
export const SHOWN_FOR = 6000;

/** A feature's title (t) or description (d). */
export const featureText = (id: string, part: "t" | "d") => t(`f.${id}.${part}` as Key);
