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
      {/* Until there is something to download, the button only says so. */}
      {!released && <button type="button" className="button primary" disabled>{t("home.soonButton")}</button>}
      {released && (mine ? <a href={mine.url} className="button primary">{text}</a> : <Link to="/downloads/" className="button primary">{text}</Link>)}
      <a href={repo} target="_blank" rel="noopener noreferrer" className="button"><GitHubIcon />GitHub</a>
    </div>
  );
}
