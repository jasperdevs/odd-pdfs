import { useEffect, useRef, useState } from "react";
import { Link } from "react-router";
import Commands from "../components/Commands";
import Comparison from "../components/Comparison";
import FeatureBrowser from "../components/FeatureBrowser";
import Get from "../components/Get";
import HeroDemo, { Fold } from "../components/HeroDemo";
import { systemIcons } from "../components/Icons";
import { Name } from "../components/Logo";
import { BigLogo, FactPicture, MissingPicture, OddOneOut, PageLine, QuestionTiles, Rings } from "../components/Patterns";
import AppPicture from "../components/Pictures";
import Race from "../components/Race";
import StickerPile from "../components/StickerPile";
import { featureText, highlights } from "../data/features";
import { discord, released, repo } from "../data/release";
import { systems } from "../data/systems";
import { linked, t, type Key } from "../i18n";

const facts = [1, 2, 3, 4, 5, 6] as const;
const missing = ["edit", "certificate", "phone", "online"] as const;
// There are three tiles in a row next to them, and the first is as wide as two.
const questions = [released ? "warning" : "out", "systems", "offline", "black", "edit", "sign", "signed", "notes", "forms", "scans", "password", "saving", "phone", "help"];

function Help() {
  const [before, server, between, issues, after] = t("q.help.a").split(/[[\]]/);
  return <>{before}<a href={discord} target="_blank" rel="noopener noreferrer">{server}</a>{between}<a href={`${repo}/issues`} target="_blank" rel="noopener noreferrer">{issues}</a>{after}</>;
}

export default function Home() {
  const [question, setQuestion] = useState("");
  const list = useRef<HTMLDivElement>(null);
  const [before, odd, after] = linked("about.2");
  const choose = (id: string) => {
    const at = questions.indexOf(id);
    list.current!.querySelectorAll("details").forEach((item, i) => { item.open = i === at && !item.open; });
    list.current!.children[at].scrollIntoView({ block: "nearest", behavior: "smooth" });
  };

  // Each heading gets highlighted once, when it is well in view.
  useEffect(() => {
    const moves = matchMedia("(prefers-reduced-motion: no-preference)").matches;
    const letGo = (event: Event) => { (event.currentTarget as HTMLElement).style.width = ""; };
    const watch = new IntersectionObserver((entries) => {
      for (const { isIntersecting, target } of entries) {
        if (!isIntersecting) continue;
        // A heading in two lines is as wide as its column, so it gets the width of its text while it is highlighted.
        if (moves) {
          const text = document.createRange();
          text.selectNodeContents(target);
          (target as HTMLElement).style.width = `${Math.ceil(text.getBoundingClientRect().width) + 1}px`;
          target.addEventListener("animationend", letGo, { once: true });
        }
        target.classList.add("picked");
        watch.unobserve(target);
      }
    }, { rootMargin: "0px 0px -22% 0px", threshold: 1 });
    // Not before the letters are there, because the highlight is as wide as they are.
    let gone = false;
    document.fonts.load("1em Oddface").catch(() => undefined).then(() => {
      if (!gone) document.querySelectorAll(".section > h2, .split h2, .about h2").forEach((heading) => watch.observe(heading));
    });
    return () => { gone = true; watch.disconnect(); };
  }, []);

  return (
    <>
      <HeroDemo>
        <div className="hero-name"><Name /></div>
        <h1>{t("home.tagline")}</h1>
        <p>{t("home.desc")} {t("home.four")}</p>
        <Get />
        <ul className="systems">
          {systems.map((system) => <li key={system}><Link to="/downloads/">{systemIcons[system]}{system}</Link></li>)}
        </ul>
      </HeroDemo>

      <section className="wrap highlights">
        {highlights.map((feature) => (
          <article key={feature}>
            <div className="picture"><AppPicture id={feature} about={featureText(feature, "t")} /></div>
            <div>
              <h2>{featureText(feature, "t")}</h2>
              <p>{featureText(feature, "d")}</p>
            </div>
          </article>
        ))}
        <BigLogo at="start" />
        <BigLogo at="into-features" />
      </section>

      <div className="band">
        <section className="wrap section">
          <h2>{t("home.everything")}</h2>
          <FeatureBrowser />
        </section>
      </div>

      <section className="wrap section">
        <h2>{t("not.t")}</h2>
        <p className="lead">{t("not.d")}</p>
        <div className="cards">
          {missing.map((id) => (
            <article key={id}>
              <MissingPicture of={id} />
              <div>
                <h3>{t(`not.${id}.t`)}</h3>
                <p>{t(`not.${id}.d`)}</p>
              </div>
            </article>
          ))}
        </div>
      </section>

      <section className="wrap section">
        <BigLogo at="into-comparison" />
        <h2>{t("home.good")}</h2>
        <dl className="facts">
          {facts.map((n) => (
            <div key={n}>
              <FactPicture of={n} />
              <dt>{t(`fact.${n}.t`)}</dt>
              <dd>{t(`fact.${n}.d`)}</dd>
            </div>
          ))}
        </dl>
        <Race />
      </section>

      <section className="wrap section">
        <h2>{t("cli.t")}</h2>
        <p className="lead">{t("cli.d")}</p>
        <Commands />
      </section>

      <PageLine />

      <div className="band">
        <section className="wrap section">
          <BigLogo at="into-about" />
          <h2>{t("home.compare")}</h2>
          <Comparison />
          <p className="quiet">{t("home.compareNote")} {!released && t("home.compareSoon")}</p>
          <p className="more"><Link to="/compare/">{t("home.compareMore")}</Link></p>
        </section>
      </div>

      <section className="wrap section about">
        <div>
          <h2>{t("about.t")}</h2>
          <p>{t("about.1")}</p>
          <p>{before}<a href="https://getoddsnap.com/">{odd}</a>{after}</p>
        </div>
        <OddOneOut />
      </section>

      <section className="wrap section split">
        <div>
          <h2>{t("home.questions")}</h2>
          <QuestionTiles of={questions} open={question} choose={choose} />
        </div>
        <div ref={list} className="questions">
          {questions.map((id) => (
            <details key={id} onToggle={(e) => { const { open } = e.currentTarget; setQuestion((now) => (open ? id : now === id ? "" : now)); }}>
              <summary>{t(`q.${id}.q` as Key)}</summary>
              <p>{id === "help" ? <Help /> : t(`q.${id}.a` as Key)}</p>
            </details>
          ))}
        </div>
      </section>

      <section className="last on-brand as-page">
        <Rings />
        <Fold />
        <StickerPile />
        <div>
          <h2>{t(released ? "home.first" : "home.firstSoon")}</h2>
          <Get />
        </div>
      </section>
    </>
  );
}
