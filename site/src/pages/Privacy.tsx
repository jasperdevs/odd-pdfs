import { PageHeader } from "../components/Page";
import { repo } from "../data/release";
import { language, linked, t, type Key } from "../i18n";

const updatedAt = new Date(2026, 11, 24);

const sections: [Key, Key[]][] = [
  ["pv.collect.t", ["pv.collect.1", "pv.collect.2"]],
  ["pv.files.t", ["pv.files.1", "pv.files.2"]],
  ["pv.kept.t", ["pv.kept.1", "pv.kept.2"]],
  ["pv.updates.t", ["pv.updates.1"]],
  ["pv.links.t", ["pv.links.1"]],
  ["pv.changes.t", ["pv.changes.1"]],
];

export default function Privacy() {
  const [beforeLink, link, afterLink] = linked("pv.contact.1");

  return (
    <div className="wrap prose">
      <PageHeader pattern="privacy" title={t("foot.privacy")}>{t("pv.intro")}</PageHeader>

      <p className="quiet">
        {t("pv.updated", { date: updatedAt.toLocaleDateString(language, { year: "numeric", month: "long", day: "numeric" }) })}
      </p>

      {sections.map(([title, paragraphs]) => (
        <section key={title}>
          <h2>{t(title)}</h2>
          {paragraphs.map((paragraph) => <p key={paragraph}>{t(paragraph)}</p>)}
        </section>
      ))}

      <section>
        <h2>{t("pv.contact.t")}</h2>
        <p>{beforeLink}<a href={repo} target="_blank" rel="noopener noreferrer">{link}</a>{afterLink}</p>
      </section>
    </div>
  );
}
