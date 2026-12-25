import type { ReactNode } from "react";
import AppPicture from "../components/Pictures";
import { DownloadIcon, systemIcons } from "../components/Icons";
import { PageHeader } from "../components/Page";
import { downloads, released, repo } from "../data/release";
import { here, processor, systems, type System } from "../data/systems";
import { t, type Key } from "../i18n";

const about: Record<System, Key> = { Windows: "dl.windows", Mac: "dl.mac", Linux: "dl.linux" };
const first: Record<System, Key[]> = { Windows: ["dl.w.1", "dl.w.2", "dl.w.3"], Mac: ["dl.m.1", "dl.m.2", "dl.m.3"], Linux: ["dl.l.1", "dl.l.2", "dl.l.3"] };
// The visitor's own system comes first.
const inOrder = [...systems].sort((a, b) => Number(b === here) - Number(a === here));

const System = ({ of, children }: { of: System; children: ReactNode }) => <section><h3>{systemIcons[of]}{of}</h3>{children}</section>;

export default function Downloads() {
  return (
    <div className="wrap">
      <PageHeader pattern="downloads" title={t("nav.downloads")}>{t(released ? "dl.intro" : "dl.introSoon")}</PageHeader>
      <div className="all-three"><AppPicture id="all-three" about={t("dl.three")} /></div>

      <div className="release">
        <h2>{t(released ? "dl.latest" : "home.soonButton")}</h2>
        {!released && <p className="quiet">{t("dl.soon.d")}</p>}
        <div className="three">
          {inOrder.map((system) => (
            <System key={system} of={system}>
              <p className="quiet">{t(about[system])}</p>
              {released && (
                <ul className="downloads">
                  {downloads.filter((item) => item.system === system).map((item) => (
                    <li key={item.url}><a href={item.url} className={`button ${system === here && item.processor === processor ? "primary" : ""}`}><DownloadIcon />{item.name}</a></li>
                  ))}
                </ul>
              )}
            </System>
          ))}
        </div>
        {released && <p className="more"><a href={`${repo}/releases`} target="_blank" rel="noopener noreferrer">{t("dl.older")}</a></p>}
      </div>

      <div className="release">
        <h2>{t("dl.first")}</h2>
        <p className="quiet">{t(released ? "dl.firstWhy" : "dl.firstWhySoon")} {t("dl.check")}</p>
        <div className="three">
          {inOrder.map((system) => <System key={system} of={system}><ol>{first[system].map((step) => <li key={step}>{t(step)}</li>)}</ol></System>)}
        </div>
      </div>
    </div>
  );
}
