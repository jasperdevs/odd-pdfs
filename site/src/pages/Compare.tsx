import Comparison from "../components/Comparison";
import { PageHeader } from "../components/Page";
import data from "../data/comparison.json";
import { released } from "../data/release";
import { t } from "../i18n";

const notes = data.notes as unknown as { app: string; text: string; sources: [string, string][] }[];

/** The texts about the other apps are only in English, like the pages they are from. */
export default function Compare() {
  return (
    <div className="wrap prose">
      <PageHeader pattern="compare" title={t("nav.compare")}>{t("cp.intro")}</PageHeader>
      <div className="band compare-band"><Comparison /></div>
      <p className="quiet">{t("home.compareNote").replace(/^\* /, "")} {!released && t("home.compareSoon")}</p>
      {notes.map(({ app, text, sources }) => (
        <section key={app} lang="en" dir="ltr">
          <h2>{app}</h2>
          <p>{text}</p>
          <p className="where">{t("cp.where")}: {sources.map(([name, url], i) => <span key={url}>{i > 0 && ", "}<a href={url} target="_blank" rel="noopener noreferrer">{name}</a></span>)}</p>
        </section>
      ))}
    </div>
  );
}
