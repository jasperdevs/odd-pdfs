import { useState } from "react";
import commands from "../data/commands.json";
import { repo } from "../data/release";
import { t, type Key } from "../i18n";

/** Commands to copy. A test of the app tries each of them, so they are real. */
export default function Commands() {
  const [copied, setCopied] = useState("");
  const copy = (line: string) => navigator.clipboard.writeText(line).then(() => { setCopied(line); setTimeout(() => setCopied(""), 1400); }, () => {});
  return (
    <div className="commands on-color">
      <ul>
        {commands.map(({ id, line }) => (
          <li key={id}>
            <span>{t(`cli.${id}` as Key)}</span>
            <code tabIndex={0}>{line}</code>
            <button type="button" className="button" onClick={() => copy(line)} aria-label={`${t("cli.copy")} ${line}`}><span aria-live="polite">{t(copied === line ? "cli.copied" : "cli.copy")}</span></button>
          </li>
        ))}
      </ul>
      <a href={`${repo}/blob/main/docs/COMMANDS.md`} target="_blank" rel="noopener noreferrer">{t("cli.all")}</a>
    </div>
  );
}
