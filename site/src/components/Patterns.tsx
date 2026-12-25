import { useEffect, useRef, useState, type CSSProperties, type ReactNode } from "react";
import { LOGO } from "./shapes";
import { t, type Key } from "../i18n";

/** Pictures made from the logo. Each one shows what its place on the page is about, and moves while it can be seen. */
function Moving({ name, children }: { name: string; children: ReactNode }) {
  const ref = useRef<HTMLDivElement>(null);
  const [seen, setSeen] = useState(false);
  useEffect(() => {
    const watcher = new IntersectionObserver(([entry]) => setSeen(entry.isIntersecting));
    watcher.observe(ref.current!);
    return () => watcher.disconnect();
  }, []);
  return <div ref={ref} className={`moving ${name} ${seen ? "" : "unseen"}`} aria-hidden="true">{children}</div>;
}

const BRAND = "#c2141b", DEEP = "#91020d", MID = "#d6302e", PALE = "#fec4bc", WHITE = "#fff", DETAIL = "#ffe169", BLACK = "#14171a";
const stroke = (color: string, width = 5) => ({ fill: "none", stroke: color, strokeWidth: width, strokeLinecap: "round", strokeLinejoin: "round" }) as const;
const range = (n: number) => Array.from({ length: n }, (_, i) => i);
const wait = (seconds: number) => ({ animationDelay: `${seconds}s` }) as CSSProperties;

/** The logo around a point, this wide. What moves goes in the group, so it turns around that point. */
function Mark({ x, y, size, fill = WHITE, className, style, outline }: { x: number; y: number; size: number; fill?: string; className?: string; style?: CSSProperties; outline?: string }) {
  return (
    <g transform={`translate(${x} ${y})`}>
      <g className={className} style={style}>
        <g transform={`scale(${size / 480}) translate(-256 -256)`}>
          {outline && <path d={LOGO} fill={outline} stroke={outline} strokeWidth="90" strokeLinejoin="round" />}
          <path d={LOGO} fill={fill} fillRule="evenodd" />
        </g>
      </g>
    </g>
  );
}

const Panel = ({ children }: { children: ReactNode }) => (
  <svg viewBox="0 0 420 185" preserveAspectRatio="xMidYMid slice"><path fill={BRAND} d="M0 0h420v185H0z" />{children}</svg>
);

const Large = () => <i><svg viewBox="16 16 480 480"><path d={LOGO} fill="currentColor" fillRule="evenodd" /></svg></i>;

/** A large, faint logo that runs from one part of the home page into the next, behind everything. Now and then it turns around. */
export const BigLogo = ({ at }: { at: "start" | "into-features" | "into-comparison" | "into-about" }) => <Moving name={`big-logo ${at}`}><Large /></Moving>;

/** The same on the other pages, cut off by an edge. */
export const Backdrop = ({ of }: { of: "low" | "left" | "peek" | "roll" }) => <Moving name={`backdrop ${of}`}><Large /></Moving>;

/** At the top: two large logos that turn over now and then, like a page. */
export const HeroBursts = () => <div className="bursts" aria-hidden="true"><i /><i /></div>;

/** At the bottom: rings that go out from the download button. */
export const Rings = () => <Moving name="rings">{range(5).map((i) => <i key={i} style={wait(i * -1.8)} />)}</Moving>;

/** A page with nothing special about it, in the middle of a box like the logo's. */
const plainPage = "M150 66h142q12 0 21 9l70 70q9 9 9 21v244q0 36-36 36H150q-36 0-36-36V102q0-36 36-36z";

/**
 * Pages turn over in the middle one at a time, and each has the logo on its back. Only transforms and opacity move, so
 * that all of it starts over in the same frame, which cannot be seen.
 */
export function PageLine() {
  const middle = 17, page = <svg viewBox="16 16 480 480"><path d={plainPage} fill="currentColor" /></svg>;
  const burst = <svg viewBox="16 16 480 480"><path d={LOGO} fill="currentColor" fillRule="evenodd" /></svg>;
  return (
    <Moving name="page-line">
      <div className="line">
        {range(middle * 2 + 2).map((i) => (
          <span key={i} className={i === middle + 1 ? "turns" : undefined}>{page}{i <= middle + 1 && <span className={i <= middle ? "shot" : "shot next"}>{burst}</span>}</span>
        ))}
      </div>
    </Moving>
  );
}

/** About the name: rows of the same page, until one turns into the logo and the others make room. */
export function OddOneOut() {
  const odd = { x: 4, y: 1 }, outline = "M-18-24H8L19-13V24H-18z";
  return (
    <Moving name="odd-one">
      <svg viewBox="0 0 616 352">
        <path fill={BRAND} d="M0 0h616v352H0z" />
        {range(7).flatMap((i) => range(4).map((j) => {
          const dx = i - odd.x, dy = j - odd.y, far = Math.hypot(dx, dy), push = 21 / far ** 1.4;
          const style = { "--x": `${(dx / far) * push}px`, "--y": `${(dy / far) * push}px`, "--turn": `${(dx * 9) / far ** 1.4}deg` } as CSSProperties;
          return far > 0 && <g key={`${i} ${j}`} transform={`translate(${i * 84 + 56} ${j * 84 + 50})`}><path className="pushed" style={style} d={outline} fill="none" stroke="#f1564d" strokeWidth="8" strokeLinejoin="round" /></g>;
        }))}
        <g transform={`translate(${odd.x * 84 + 56} ${odd.y * 84 + 50})`}><path className="was-plain" d={outline} fill="none" stroke="#f1564d" strokeWidth="8" strokeLinejoin="round" /></g>
        <Mark x={odd.x * 84 + 56} y={odd.y * 84 + 50} size={104} className="is-odd" />
      </svg>
    </Moving>
  );
}

/** Downloads: logos fill up like a progress bar. */
const Filling = () => (
  <Panel>
    {range(9).flatMap((i) => range(4).map((j) => (
      <Mark key={`${i} ${j}`} x={i * 46 + 26} y={j * 44 + 26} size={36} fill="currentColor" className="fill" style={wait(i * 0.28 + ((j * 5 + i * 3) % 4) * 0.07)} />
    )))}
  </Panel>
);

const HEART = [".xxx.xxx.", "xxxxxxxxx", "xxxxxxxxx", ".xxxxxxx.", "..xxxxx..", "...xxx...", "....x...."];

/** Donate: a heart that beats from its middle. */
const Heart = () => (
  <Panel>
    {range(17).flatMap((i) => HEART.map((row, j) => {
      const inside = row[i - 4] === "x", x = i * 25 + 10, y = j * 25 + 18;
      return inside
        ? <Mark key={`${i} ${j}`} x={x} y={y} size={23} className="beat" style={wait(Math.hypot(i - 8, j - 2.5) * 0.06)} />
        : <Mark key={`${i} ${j}`} x={x} y={y} size={11} fill={MID} />;
    }))}
  </Panel>
);

/** Privacy: lines of logos where some get blacked out. */
const Covering = () => (
  <Panel>
    {range(4).flatMap((j) => range(9).map((i) => i < [9, 7, 8, 5][j] && <Mark key={`${i} ${j}`} x={i * 44 + 34} y={j * 42 + 30} size={32} fill={i ? "#ff8b7f" : WHITE} />))}
    {[[2, 0, 3], [1, 1, 5], [4, 2, 4], [1, 3, 3]].map(([i, j, long], n) => (
      <rect key={n} className="cover" style={wait(n * 0.55)} x={i * 44 + 14} y={j * 42 + 12} width={long * 44 - 2} height="36" rx="3" fill={BLACK} />
    ))}
  </Panel>
);

/** A page that is not there: a magnifier looks everywhere for the one that is missing. */
const Searching = () => (
  <Panel>
    {range(7).flatMap((i) => range(3).map((j) => !(i === 4 && j === 1) && <Mark key={`${i} ${j}`} x={i * 58 + 36} y={j * 56 + 37} size={42} fill={(i + j) % 2 ? MID : "#ff8b7f"} />))}
    <g className="search"><circle r="28" {...stroke(WHITE, 5)} /><path d="m21 21 19 19" {...stroke(WHITE, 9)} /></g>
  </Panel>
);

/** Compare: the same page many times, and one that is not. */
const Different = () => (
  <Panel>
    {range(8).flatMap((i) => range(3).map((j) => {
      const x = i * 54 + 22, y = j * 58 + 34;
      return i === 5 && j === 1 ? <Mark key="odd" x={x} y={y} size={52} className="beat" /> : <path key={`${i} ${j}`} transform={`translate(${x} ${y})`} d="M-13-17H5L13-9V17H-13z" fill={MID} stroke={MID} strokeWidth="6" strokeLinejoin="round" />;
    }))}
  </Panel>
);

const headers = { downloads: Filling, donate: Heart, privacy: Covering, compare: Different, missing: Searching };
export type HeaderPattern = keyof typeof headers;
export function HeaderPicture({ of }: { of: HeaderPattern }) {
  const Picture = headers[of];
  return <Moving name="header-picture"><Picture /></Moving>;
}

const words = { fontWeight: 700, textAnchor: "middle", dominantBaseline: "central" } as const;

/** A page with a folded corner, around 50, 50. */
const Sheet = ({ fill = WHITE, fold = PALE, children }: { fill?: string; fold?: string; children?: ReactNode }) => (
  <><path d="M28 12h30l16 16v56a5 5 0 0 1-5 5H28a5 5 0 0 1-5-5V17a5 5 0 0 1 5-5z" fill={fill} /><path d="M58 12v11a5 5 0 0 0 5 5h11z" fill={fold} />{children}</>
);
const Words = ({ from = 42, to = 76, color = "#ff8b7f" }: { from?: number; to?: number; color?: string }) => range(Math.floor((to - from) / 11) + 1).map((i) => <path key={i} d={`M33 ${from + i * 11}h${i % 2 ? 24 : 32}`} {...stroke(color, 5)} />);

/** What each question is about: [background, picture]. */
const tiles: Record<string, [string, ReactNode]> = {
  out: [BRAND, <><path d="M30 78h140" {...stroke(MID, 12)} /><path className="slash" pathLength={1} d="M30 78h92" {...stroke(WHITE, 12)} /><Mark x={100} y={36} size={48} className="hop" /></>],
  warning: [BRAND, <><path d="M100 14 146 84H54z" fill={WHITE} stroke={WHITE} strokeWidth="8" strokeLinejoin="round" /><path className="blink" d="M100 40v20M100 73v1" {...stroke(BRAND, 8)} /></>],
  systems: [PALE, <>{([[14, 14], [54, 14], [14, 54]]).map(([x, y]) => <rect key={`${x} ${y}`} x={x} y={y} width="32" height="32" rx="6" fill={BRAND} />)}<Mark x={70} y={70} size={38} fill={BRAND} className="stand-out" /></>],
  offline: [DEEP, <>{[14, 25, 36].map((r, i) => <path key={r} className="vanish" style={wait(-i * 0.15)} d={`M${50 - r} ${62 - r * 0.45}A${r * 1.25} ${r * 1.25} 0 0 1 ${50 + r} ${62 - r * 0.45}`} {...stroke(WHITE)} />)}<circle cx="50" cy="74" r="6" fill={WHITE} /><path className="slash" pathLength={1} d="M22 18 78 86" {...stroke(DETAIL, 6)} /></>],
  black: [MID, <Sheet><Words /><rect className="cover" x="29" y="46" width="40" height="14" fill={BLACK} /></Sheet>],
  edit: [PALE, <><text x="44" y="54" fontSize="50" fill={BRAND} {...words}>Aa</text><path className="blink" d="M82 26v50" {...stroke(BLACK, 5)} /></>],
  sign: [BLACK, <><path className="slash" pathLength={1} d="M14 62c8-30 18-34 20-24s-10 32-4 32 10-24 16-24-2 20 4 20 8-14 14-14 2 12 8 12 8-6 14-8" {...stroke(WHITE, 5)} /><path d="M14 82h72" {...stroke("#ff8b7f", 4)} /></>],
  signed: [BRAND, <><Mark x={50} y={42} size={66} className="half-turn" /><path d="M37 74v18l13-8 13 8V74" fill={PALE} /></>],
  notes: [WHITE, <><path className="hop" d="M18 18h64a6 6 0 0 1 6 6v38a6 6 0 0 1-6 6H48L32 84V68H18a6 6 0 0 1-6-6V24a6 6 0 0 1 6-6z" fill={BRAND} /><path d="M28 36h44M28 50h28" {...stroke(WHITE, 5)} /></>],
  forms: [DEEP, <><rect x="14" y="20" width="26" height="26" rx="5" fill="none" stroke={PALE} strokeWidth="5" /><rect x="14" y="56" width="26" height="26" rx="5" fill="none" stroke={PALE} strokeWidth="5" /><path className="slash" pathLength={1} d="m20 33 6 6 12-15" {...stroke(WHITE, 6)} /><path d="M52 33h34M52 69h24" {...stroke("#ff8b7f", 6)} /></>],
  scans: [PALE, <Sheet fold="#ff8b7f"><Words color={BRAND} /><path className="scan" d="M12 50h76" {...stroke(BLACK, 4)} /></Sheet>],
  password: [BRAND, <g className="press"><path d="M32 46V34a18 18 0 0 1 36 0v12" {...stroke(PALE, 8)} /><rect x="22" y="44" width="56" height="42" rx="9" fill={WHITE} /><circle cx="50" cy="62" r="6" fill={BRAND} /><path d="M50 62v11" {...stroke(BRAND, 5)} /></g>],
  saving: [MID, <><g transform="translate(-6 -2) scale(0.86)"><Sheet fill="#f1564d" fold="#ff8b7f" /></g><g className="hop"><g transform="translate(18 14) scale(0.86)"><Sheet><Words /></Sheet></g></g></>],
  phone: [WHITE, <><rect x="30" y="10" width="40" height="80" rx="9" fill={BRAND} /><path d="M45 80h10" {...stroke(WHITE, 4)} /><path className="slash" pathLength={1} d="M18 16 82 88" {...stroke(BLACK, 7)} /></>],
  help: [DEEP, <><path d="M16 14h44a7 7 0 0 1 7 7v24a7 7 0 0 1-7 7H34L20 64V52h-4a7 7 0 0 1-7-7V21a7 7 0 0 1 7-7z" fill={PALE} /><path className="hop" d="M42 40h42a7 7 0 0 1 7 7v24a7 7 0 0 1-7 7h-4v12L66 78H42a7 7 0 0 1-7-7V47a7 7 0 0 1 7-7z" fill={WHITE} /><path d="M49 59v.1M63 59v.1M77 59v.1" {...stroke(BRAND, 8)} /></>],
};

/** What each fact is about, in the same order. */
const factPictures: [string, ReactNode][] = [
  [BRAND, <g className="heartbeat"><path d="M50 87C22 68 10 53 10 36a21 21 0 0 1 40-9 21 21 0 0 1 40 9c0 17-12 32-40 51z" fill={WHITE} /><Mark x={50} y={47} size={40} fill={BRAND} /></g>],
  [PALE, <><path d="M50 18H20a8 8 0 0 0-8 8v48a8 8 0 0 0 8 8h30z" fill={WHITE} /><path d="M50 18h30a8 8 0 0 1 8 8v48a8 8 0 0 1-8 8H50z" fill={BLACK} /><Mark x={50} y={50} size={42} fill="#f1564d" className="half-turn" /></>],
  [DEEP, <><rect x="10" y="17" width="80" height="54" rx="7" fill={WHITE} /><path d="M50 72v12m-17 0h34" {...stroke(WHITE, 6)} /><Mark x={50} y={44} size={42} fill={BRAND} className="stay-in" /></>],
  [PALE, <><circle cx="50" cy="36" r="17" fill={BRAND} /><path d="M18 86a32 27 0 0 1 64 0z" fill={BRAND} /><path className="slash" pathLength={1} d="M18 16 82 88" {...stroke(BLACK, 7)} /></>],
  [BRAND, <><path d="M20 14h50l16 16v50a6 6 0 0 1-6 6H20a6 6 0 0 1-6-6V20a6 6 0 0 1 6-6z" fill={WHITE} /><path d="M32 14h32v20H32z" fill="#ff8b7f" /><path d="M28 50h44v36H28z" fill={PALE} /><path className="slash" pathLength={1} d="m38 68 9 9 16-18" {...stroke(BRAND, 7)} /></>],
  [MID, <><g className="around"><path d="M50 12a38 38 0 0 1 38 38M50 88a38 38 0 0 1-38-38" {...stroke(WHITE, 6)} /><path d="m78 42 10 10 9-11M22 58 12 48 3 59" {...stroke(WHITE, 6)} /></g><Mark x={50} y={50} size={42} /></>],
];

/** What it does not do, each crossed out. */
const missing: Record<string, ReactNode> = {
  edit: <><text x="150" y="98" fontSize="92" fill={WHITE} {...words}>Aa</text><path className="blink" d="M222 52v92" {...stroke(PALE, 7)} /></>,
  certificate: <><path d="M118 128v52l32-20 32 20v-52" fill={PALE} /><Mark x={150} y={88} size={132} /></>,
  phone: <><rect x="106" y="26" width="88" height="148" rx="18" fill={WHITE} /><rect x="116" y="42" width="68" height="108" rx="4" fill={PALE} /><path d="M140 162h20" {...stroke(BRAND, 6)} /></>,
  online: <><circle cx="98" cy="78" r="26" fill={PALE} /><path d="M50 160a48 42 0 0 1 96 0z" fill={PALE} /><circle cx="202" cy="78" r="26" fill={WHITE} /><path d="M154 160a48 42 0 0 1 96 0z" fill={WHITE} /></>,
};
export const MissingPicture = ({ of }: { of: string }) => (
  <Moving name="missing-picture"><svg viewBox="0 0 300 200"><path fill={BRAND} d="M0 0h300v200H0z" />{missing[of]}<path className="slash" pathLength={1} d="M62 26 238 174" fill="none" stroke={BRAND} strokeWidth="26" strokeLinecap="round" /><path className="slash" pathLength={1} d="M62 26 238 174" {...stroke(DETAIL, 11)} /></svg></Moving>
);

export const FactPicture = ({ of }: { of: number }) => {
  const [color, picture] = factPictures[of - 1];
  return <Moving name="fact-picture"><svg viewBox="0 0 100 100"><path fill={color} d="M0 0h100v100H0z" />{picture}</svg></Moving>;
};

/** Next to the questions: a tile for each, which opens it. The questions themselves do the same for a keyboard. */
export function QuestionTiles({ of, open, choose }: { of: readonly string[]; open: string; choose: (question: string) => void }) {
  return (
    <Moving name="tiles">
      {of.map((id, i) => {
        const [color, picture] = tiles[id];
        return (
          <button key={id} type="button" tabIndex={-1} title={t(`q.${id}.q` as Key)} className={open === id ? "current" : undefined} style={{ background: color }} onClick={() => choose(id)}>
            <svg viewBox={i ? "0 0 100 100" : "0 0 200 100"}>{picture}</svg>
          </button>
        );
      })}
    </Moving>
  );
}
