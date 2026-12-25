/** The measured times to show, from docs-internal/SPEED.md: tables between two marks, as odd-suite/design/website.md says. */
import { readFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

export const speedFile = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../../docs-internal/SPEED.md");
const units = { ms: 1, s: 1000, min: 60_000 };

export function readSpeed() {
  return [...readFileSync(speedFile, "utf8").matchAll(/<!-- speed -->([\s\S]*?)<!-- \/speed -->/g)].map(([, part]) => {
    const lines = part.split("\n").map((line) => line.trim()).filter(Boolean);
    const rows = lines.filter((line) => line.startsWith("|")).map((line) => line.split("|").slice(1, -1).map((cell) => cell.trim()));
    const runs = rows.slice(2).map(([name, time]) => {
      const [, number, unit] = /^([\d.,]+) (ms|s|min)$/.exec(time) ?? [];
      if (!number) throw new Error(`SPEED.md: "${time}" is no time`);
      return { name, ms: Number(number.replace(",", "")) * units[unit] };
    });
    const how = lines.filter((line) => !line.startsWith("|")).join(" ");
    if (!runs.length || !how) throw new Error("SPEED.md: a table without times, or without how they were measured");
    return { what: rows[0][0], runs, how };
  });
}
