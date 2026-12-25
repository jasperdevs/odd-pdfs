import { Link } from "react-router";
import { DownloadIcon, GitHubIcon } from "./Icons";
import { downloads, released, repo } from "../data/release";
import { here, processor } from "../data/systems";
import { t } from "../i18n";

/** The main buttons. A Mac doesn't say which kind it is, and Linux needs a word of help, so they go to the page with all of them. */
export default function Get() {
  const mine = here === "Windows" && downloads.find((item) => item.system === here && item.processor === processor);
  const text = <><DownloadIcon />{t("home.download")}</>;
  return (
    <div className="get">
      {released && (mine ? <a href={mine.url} className="button primary">{text}</a> : <Link to="/downloads/" className="button primary">{text}</Link>)}
      <a href={repo} target="_blank" rel="noopener noreferrer" className={`button ${released ? "" : "primary"}`}><GitHubIcon />{released ? "GitHub" : t("home.follow")}</a>
      {!released && <Link to="/downloads/" className="button">{t("home.when")}</Link>}
    </div>
  );
}
