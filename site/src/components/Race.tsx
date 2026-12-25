import { useEffect, useRef, useState } from "react";
import speed from "virtual:speed";
import { repo } from "../data/release";
import { t } from "../i18n";

const LANE = 24;
export const race = speed[0];
export const say = (ms: number) => (ms < 100 ? `${+ms.toPrecision(2)} ms` : ms < 60_000 ? `${(ms / 1000).toFixed(1)} s` : `${+(ms / 60_000).toFixed(1)} min`);

/** Plays measured times against each other, as long as they really took. The same on every Odd website. */
export default function Race() {
  const box = useRef<HTMLElement>(null);
  const [runs, setRuns] = useState(false);
  const longest = Math.max(...race.runs.map((run) => run.ms));
  // Nobody sees 20 ms, and nobody waits for 3 minutes. Then it goes at another speed, and says so.
  const factor = longest > 10_000 ? 10 ** Math.ceil(Math.log10(longest / 10_000)) : longest < 500 ? 1 / 10 ** Math.ceil(Math.log10(500 / longest)) : 1;
  const [round, setRound] = useState(0);
  const [now, setNow] = useState(Infinity);

  useEffect(() => {
    if (matchMedia("(prefers-reduced-motion: reduce)").matches) return;
    const watch = new IntersectionObserver(([entry]) => setRuns(entry.isIntersecting), { threshold: 0.15 });
    watch.observe(box.current!);
    return () => watch.disconnect();
  }, []);

  useEffect(() => {
    if (!runs) return;
    let frame = 0, start = 0;
    const step = (time: number) => {
      start ||= time;
      const at = (time - start) * factor;
      setNow(at);
      if (at < longest) frame = requestAnimationFrame(step);
    };
    frame = requestAnimationFrame(step);
    return () => cancelAnimationFrame(frame);
  }, [runs, round, factor, longest]);

  return (
    <figure className="race on-brand" ref={box}>
      <figcaption>{race.what}</figcaption>
      <dl>
        {race.runs.map((run) => {
          const at = Math.min(now, run.ms), lit = Math.floor((at / run.ms) * LANE);
          return (
            <div key={run.name}>
              <dt>{run.name}</dt>
              <dd><span className="lane" aria-hidden="true">{Array.from({ length: LANE }, (_, i) => <i key={i} className={i < lit ? "lit" : ""} />)}</span><b aria-label={say(run.ms)}>{say(at)}</b></dd>
            </div>
          );
        })}
      </dl>
      <p>{race.how} {factor > 1 ? t("race.faster", { 0: factor }) : factor < 1 ? t("race.slower", { 0: Math.round(1 / factor) }) : ""} <a href={`${repo}/blob/main/docs-internal/SPEED.md`} target="_blank" rel="noopener noreferrer">{t("race.how")}</a></p>
      {runs && <button type="button" className="button" disabled={now < longest} onClick={() => setRound(round + 1)}>{t("race.again")}</button>}
    </figure>
  );
}
