import type { CSSProperties, ReactNode } from "react";
import { icons } from "./app-icons";
import { LOGO } from "./shapes";

/**
 * The parts that pictures of the app are put together from. A picture is 120 units wide, and --u is one of them, so
 * everything grows and shrinks with it.
 */
export type IconName = keyof typeof icons;
export const u = (n: number) => `calc(var(--u) * ${n})`;
export const at = (left: number, top: number, width?: number, height?: number): CSSProperties =>
  ({ position: "absolute", left: u(left), top: u(top), width: width === undefined ? undefined : u(width), height: height === undefined ? undefined : u(height) });
/** The how manieth thing it is that happens in a picture. */
export const nth = (n: number) => ({ "--n": n }) as CSSProperties;

export const Icon = ({ of, size = 2 }: { of: IconName; size?: number }) => (
  <svg className="i" viewBox="0 0 20 20" style={{ width: u(size), height: u(size) }} fill="currentColor"><path d={icons[of]} /></svg>
);

const Tile = () => (
  <svg className="tile" viewBox="0 0 1024 1024"><rect width="1024" height="1024" rx="230" fill="#0b2fb8" /><path fill="#fff" fillRule="evenodd" transform="translate(512 512) scale(1.7236) translate(-256 -256)" d={LOGO} /></svg>
);

const LEFT: IconName[] = ["Panel", "Open", "Save", "Print"];
export const TOOLS = ["Select", "Highlight", "Pen", "Text", "Note", "Shapes", "Sign", "BlackOut"] as const satisfies readonly IconName[];
const RIGHT: IconName[] = ["Pages", "Search", "More"];

export const Buttons = ({ of, on }: { of: readonly IconName[]; on?: IconName }) => of.map((name) => <span key={name} className={name === on ? "b on" : "b"}><Icon of={name} /></span>);

type System = "windows" | "mac" | "linux";
type WinProps = { files?: string[]; tool?: IconName; page?: string; dark?: boolean; system?: System; narrow?: boolean; bar?: ReactNode; style?: CSSProperties; className?: string; children: ReactNode };

/** The app's window: tabs, the bar with the tools, and what is below them. */
export function Win({ files = ["Rental agreement.pdf"], tool = "Select", page = "1 / 4", dark, system = "windows", narrow, bar, style, className = "", children }: WinProps) {
  return (
    <div className={`win ${dark ? "dark" : ""} ${system} ${className}`} style={style}>
      <div className="tabs">
        {system === "mac" && <span className="lights"><i /><i /><i /></span>}
        {system === "windows" && <Tile />}
        {files.map((file, i) => <span key={file} className={i ? "tab" : "tab now"}><span>{file}</span><Icon of="Close" size={1.3} /></span>)}
        <span className="b"><Icon of="Add" size={1.6} /></span>
        {system !== "mac" && <span className="corner"><i /><i /><i /></span>}
      </div>
      <div className="tools">
        {bar ?? (
          <>
            {!narrow && <span className="group"><Buttons of={LEFT} /></span>}
            <span className="group"><Buttons of={TOOLS} on={tool} /></span>
            {!narrow && <span className="group"><span className="pages">{page}</span><Buttons of={RIGHT} on={tool} /></span>}
          </>
        )}
      </div>
      <div className="below">{children}</div>
    </div>
  );
}

/** A dialog of the app. */
export const Dialog = ({ title, buttons, style, className = "", dark, children }: { title: string; buttons: string[]; style?: CSSProperties; className?: string; dark?: boolean; children?: ReactNode }) => (
  <div className={`dialog ${dark ? "dark" : ""} ${className}`} style={style}>
    <b className="dialog-title">{title}</b>
    {children}
    <div className="answers">{buttons.map((name, i) => <span key={name} className={i === buttons.length - 1 ? "answer does" : "answer"}>{name}</span>)}</div>
  </div>
);

export type Small = "text" | "title" | "picture" | "chart" | "form" | "list" | "scan";
const rows = (from: number, to: number, last = 26) => {
  const many = Math.floor((to - from) / 6);
  return Array.from({ length: many + 1 }, (_, i) => <path key={i} d={`M9 ${from + i * 6}h${i === many ? last : 52 - (i % 3) * 3}`} />);
};
const small: Record<Small, ReactNode> = {
  title: <><path className="strong" d="M9 14h34" />{rows(26, 50)}{rows(62, 80, 38)}</>,
  text: <>{rows(14, 38)}{rows(50, 68, 44)}{rows(80, 86, 20)}</>,
  picture: <><rect x="9" y="11" width="52" height="34" rx="2" fill="#c3d0ff" stroke="none" /><path d="m9 45 16-19 12 13 8-8 16 14z" fill="#0b2fb8" stroke="none" />{rows(56, 86)}</>,
  chart: <><path className="strong" d="M9 13h24" /><path d="M14 58V44M26 58V36M38 58V40M50 58V26" stroke="#1b44d2" strokeWidth="8" strokeLinecap="butt" />{rows(70, 88, 30)}</>,
  form: <><path className="strong" d="M9 13h30" />{[24, 40, 56, 72].map((y) => <rect key={y} x="9" y={y} width="52" height="10" rx="2" fill="#e8edff" stroke="none" />)}</>,
  list: <>{[14, 27, 40, 53, 66, 79].map((y) => <path key={y} d={`M9 ${y}h3M18 ${y}h${43 - (y % 4) * 4}`} />)}</>,
  scan: <g transform="rotate(-4 35 50)"><rect x="4" y="4" width="62" height="92" fill="#ddd9cf" stroke="none" />{rows(16, 84)}</g>,
};
/** A page, so small that its words are lines. */
export const Mini = ({ of, className = "", style, children }: { of: Small; className?: string; style?: CSSProperties; children?: ReactNode }) => (
  <span className={`mini ${className}`} style={style}><svg viewBox="0 0 70 99">{small[of]}</svg>{children}</span>
);

const SIGNATURE = "M6 41C12 20 19 7 23 9c5 3-6 34-4 35 3 1 9-32 15-34 5-1-3 28 0 31 3 2 5-11 10-12 5-1 5 10 1 12-5 2-7-6-2-11 5-4 9 7 14 5 4-2 2-8 6-9 4 0 2 6 1 10 3-6 6-11 10-10 3 1-1 9 3 9 5 0 6-10 12-9 4 1 3 8-1 9-5 1-5-7 0-9 6-2 7 9 13 8 9-2 14-28 20-34 3-3 6 0 3 7-4 11-14 27-12 32 3 5 17-9 26-9 6 0-2 8 5 8 9 0 14-6 30-10";
const SCRAWL = "M8 14c16-6 40-9 58-8M34 9c-3 12-8 26-14 36M40 34c4-8 13-8 12 0-1 9-13 9-11 1 3-9 14-3 22-6 3 7 0 12 2 11 3-1 6-12 10-10 2 2-1 9 1 9 4 0 5-10 10-9 3 1 0 9 3 9 5 1 8-10 13-9 4 1-1 9 4 9 14 1 30-9 52-12";
export const Signature = ({ className = "", style, of }: { className?: string; style?: CSSProperties; of?: "other" }) => (
  <svg className={`signature ${className}`} viewBox="0 0 170 54" style={style}><path pathLength={1} d={of ? SCRAWL : SIGNATURE} fill="none" stroke="#16309c" strokeWidth="3.2" strokeLinecap="round" strokeLinejoin="round" /></svg>
);

export const Pointer = ({ style, className = "" }: { style?: CSSProperties; className?: string }) => (
  <svg className={`pointer ${className}`} viewBox="0 0 14 21" style={style}><path d="M1 1v16l3.8-3.6 2.5 5.9 2.5-1.1-2.5-5.7h5.2z" fill="#000" stroke="#fff" strokeWidth="1.3" strokeLinejoin="round" /></svg>
);

/** What a picture stands on: the blue, with the logo large and faint in it. */
export const Backdrop = () => <svg className="behind" viewBox="0 0 1200 800" preserveAspectRatio="xMidYMid slice"><path fill="#1b44d2" fillRule="evenodd" transform="translate(600 400) rotate(12) scale(3.4) translate(-256 -256)" d={LOGO} opacity="0.45" /></svg>;
