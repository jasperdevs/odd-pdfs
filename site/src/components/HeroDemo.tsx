import { Fragment, useEffect, useRef, useState, type CSSProperties, type PointerEvent, type ReactNode } from "react";
import { Buttons, Icon, Mini, Pointer, Signature, TOOLS, Win, nth, type IconName, type Small } from "./App";
import HowTo from "./HowTo";
import { HeroBursts } from "./Patterns";
import { PlaybackButton, usePlayback } from "./Playback";
import { t } from "../i18n";

type Mark = "marked" | "black";
const steps = [
  { name: "demo.highlight", icon: "Highlight", lasts: 4400 },
  { name: "demo.sign", icon: "Sign", lasts: 4200 },
  { name: "demo.pages", icon: "Pages", lasts: 4600 },
  { name: "demo.black", icon: "BlackOut", lasts: 5200 },
] as const;
const PAGES = 2, BLACK = 3;

const text = [
  "Nora Lindqvist rents the flat at 14 Harbour Street from Tomas Berg.",
  "The rent is due on the first day of the month. Tell the owner three months before you move out, in writing.",
  "Repairs are paid by the owner, unless the tenant threw something.",
].map((line) => line.split(" "));

/** The words that the app marks by itself, as [line, first, last]: one part to remember, and two that are nobody's business. */
const byItself: Record<Mark, [number, number, number][]> = { marked: [[1, 14, 16]], black: [[0, 0, 1], [0, 6, 8]] };
const isIn = (parts: [number, number, number][], line: number, word: number) => {
  const part = parts.findIndex(([at, first, last]) => at === line && word >= first && word <= last);
  return part < 0 ? undefined : part * 3 + word - parts[part][1];
};

const pages: Small[] = ["title", "picture", "text", "chart", "form", "list"];

/** What it is, and the app at work below. The tools work: pick one, and drag over the words. */
export default function HeroDemo({ children }: { children: ReactNode }) {
  const { playing, toggle } = usePlayback();
  const [step, setStep] = useState(() => (playing ? 0 : BLACK));
  const [seen, setSeen] = useState(true);
  const [own, setOwn] = useState<Record<string, Mark>>({});
  const drawing = useRef<string>("");
  const app = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const watcher = new IntersectionObserver(([entry]) => setSeen(entry.isIntersecting));
    watcher.observe(app.current!);
    return () => watcher.disconnect();
  }, []);

  useEffect(() => {
    if (!playing || !seen) return;
    const next = setTimeout(() => {
      setStep((now) => (now + 1) % steps.length);
      if (step === BLACK) setOwn({});
    }, steps[step].lasts);
    return () => clearTimeout(next);
  }, [playing, seen, step]);

  const pick = (n: number) => {
    if (playing) toggle();
    setStep(n);
  };

  // Dragging over words marks them with the tool that is chosen.
  const mark = (event: PointerEvent) => {
    const word = document.elementFromPoint(event.clientX, event.clientY)?.closest<HTMLElement>("[data-word]")?.dataset.word;
    if (!word || word === drawing.current) return;
    drawing.current = word;
    setOwn((now) => ({ ...now, [word]: step === BLACK ? "black" : "marked" }));
  };
  const press = (event: PointerEvent) => {
    if (event.button || step === PAGES || !(event.target as Element).closest("[data-word]")) return;
    if (playing) toggle();
    if (step === 1) setStep(0);
    drawing.current = "";
    mark(event);
  };

  const markOf = (line: number, word: number): [Mark, number | undefined] | undefined => {
    const mine = own[`${line} ${word}`];
    if (mine === "black") return ["black", undefined];
    const black = step === BLACK ? isIn(byItself.black, line, word) : undefined;
    if (black !== undefined) return ["black", black];
    if (mine) return [mine, undefined];
    const marked = isIn(byItself.marked, line, word);
    return marked === undefined ? undefined : ["marked", marked];
  };

  const tool: IconName = steps[step].icon;
  return (
    <section className={`desktop ${playing ? "" : "paused"}`}>
      <div className="desktop-scene selected">
        <HeroBursts />
        <Fold />
        <div className="desktop-text on-blue">{children}</div>
        <div className="desktop-screen" ref={app}>
          <div className={`stage hero-app at-${step}`} role="group" aria-label={t("demo.about")}>
            <div className="scene" aria-hidden="true">
              <Win
                className="whole" files={["Rental agreement.pdf", "Trip to Lisbon.pdf"]} tool={tool}
                bar={<>
                  <span className="group wide-only"><Buttons of={["Panel", "Open", "Save", "Print"]} /></span>
                  <span className="group">{TOOLS.map((name) => <Tool key={name} name={name} on={name === tool} pick={pick} />)}</span>
                  <span className="group"><span className="pages wide-only">1 / 6</span><Tool name="Pages" on={tool === "Pages"} pick={pick} /><span className="wide-only group"><Buttons of={["Search", "More"]} /></span></span>
                </>}
              >
                {step === PAGES ? (
                  <div className="hero-pages">
                    {pages.map((of, i) => <span key={of} className={i === 4 ? "slot does-lift" : i > 0 && i < 4 ? "slot does-shift" : "slot"} style={{ "--i": i } as CSSProperties}><Mini of={i === 4 ? pages[1] : i > 0 && i < 4 ? pages[i + 1] : of} className={i === 4 ? "chosen" : ""} /><span className="number">{i + 1}</span></span>)}
                    <Pointer className="does-lift" />
                  </div>
                ) : (
                  <>
                    <div className="panel hero-side wide-only">
                      <div className="panel-tabs"><Buttons of={["Pages", "Outline", "Search", "Note"]} on="Pages" /></div>
                      {pages.slice(0, 3).map((of, i) => <Mini key={of} of={of} className={i ? "" : "chosen"} />)}
                    </div>
                    <div className="sheet hero-sheet" onPointerDown={press} onPointerMove={(event) => event.buttons === 1 && drawing.current && mark(event)} onPointerUp={() => { drawing.current = ""; }}>
                      <h4>Rental agreement</h4>
                      {text.map((words, line) => (
                        <p key={line}>
                          {words.map((word, i) => {
                            const [as, n] = markOf(line, i) ?? [];
                            // The space after it belongs to it when the next word is marked too.
                            const joined = as !== undefined && markOf(line, i + 1)?.[0] === as;
                            return <Fragment key={`${i} ${as}`}><span data-word={`${line} ${i}`} className={as && `on-page ${as} ${n === undefined ? "" : "does-mark"}`} style={n === undefined ? undefined : nth(n * 0.55)}>{word}{joined && " "}</span>{!joined && " "}</Fragment>;
                          })}
                        </p>
                      ))}
                      <div className="lines"><span>{step >= 1 && <Signature className={step === 1 ? "does-sign" : ""} />}Nora Lindqvist</span><span><Signature className="other" of="other" />Tomas Berg</span></div>
                    </div>
                    {step === BLACK && <div className="chip hero-chip does-pop" style={nth(6)}><Icon of="Search" />"Lindqvist": nothing found</div>}
                    {playing && <Pointer className={`hero-pointer to-${step}`} />}
                  </>
                )}
              </Win>
            </div>
            <PlaybackButton playing={playing} toggle={toggle} about={t("demo.label")} />
          </div>
          <div className="hero-steps" role="group" aria-label={t("demo.label")}>
            {steps.map(({ name, icon, lasts }, i) => (
              <button key={name} type="button" aria-pressed={i === step} onClick={() => pick(i)}>
                <Icon of={icon} />{t(name)}
                {i === step && playing && <span className={`until-next ${seen ? "" : "waiting"}`} style={{ animationDuration: `${lasts}ms` }} />}
              </button>
            ))}
          </div>
          <p className="hero-try">{t("demo.try")}</p>
        </div>
        <HowTo />
      </div>
    </section>
  );
}

/** A tool in the bar of the picture. The four that the demo shows can be pressed there too. */
function Tool({ name, on, pick }: { name: IconName; on: boolean; pick: (step: number) => void }) {
  const step = steps.findIndex((item) => item.icon === name);
  return <span className={`b ${on ? "on" : ""} ${step < 0 ? "" : "works"}`} onClick={step < 0 ? undefined : () => pick(step)}><Icon of={name} /></span>;
}

/** The corner of the frame, folded over like a page. */
export const Fold = () => <svg className="fold" viewBox="0 0 100 100" preserveAspectRatio="none" aria-hidden="true"><path d="M0 0v100h100z" fill="#5b7cf2" /><path d="M0 0v100h100z" fill="none" stroke="#fff" strokeWidth="2" vectorEffect="non-scaling-stroke" strokeLinejoin="round" /></svg>;
