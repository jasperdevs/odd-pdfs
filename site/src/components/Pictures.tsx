import { useEffect, useRef, useState, type CSSProperties, type ReactNode } from "react";
import files from "virtual:pictures";
import { at, Backdrop, Dialog, Icon, Mini, nth, Pointer, Signature, u, Win, type IconName, type Small } from "./App";

const go = (x: number, y: number, n = 0): CSSProperties => ({ "--x": u(x), "--y": u(y), "--n": n }) as CSSProperties;
const Mark = ({ as = "marked", n = 0, children }: { as?: "marked" | "under" | "struck" | "black"; n?: number; children: ReactNode }) => (
  <span className={`on-page ${as} ${as === "under" || as === "struck" ? "does-line" : "does-mark"}`} style={nth(n)}>{children}</span>
);
const Grid = ({ pages, left = 6, top = 5, width = 15, gap = 6.5, columns = 4, change }: { pages: (Small | null)[]; left?: number; top?: number; width?: number; gap?: number; columns?: number; change?: Record<number, { className?: string; style?: CSSProperties; children?: ReactNode }> }) => pages.map((of, i) => of && (
  <Mini key={i} of={of} className={change?.[i]?.className} style={{ ...at(left + (i % columns) * (width + gap), top + Math.floor(i / columns) * (width * 1.42 + 5.5), width), ...change?.[i]?.style }}>{change?.[i]?.children}</Mini>
));
const OrganizeBar = ({ on }: { on?: IconName }) => (
  <>
    <span className="group">{(["DocumentAdd", "Export", "Split", "RotateLeft", "RotateRight", "Copy", "Delete"] as const).map((name) => <span key={name} className={name === on ? "b on" : "b"}><Icon of={name} /></span>)}</span>
    <span className="answer does" style={{ height: u(3.4), minWidth: u(9) }}>Done</span>
  </>
);
const whole = at(9, 8, 102, 78);
const Lines = ({ children }: { children?: ReactNode }) => <div className="lines"><span>{children}Nora Lindqvist</span><span>Tomas Berg</span></div>;
const Photo = ({ of }: { of: number }) => {
  const [sky, far, near] = [["#cfe0f2", "#6f9bc9", "#2f5f95"], ["#ffe3c2", "#e98b5a", "#8a3b2f"], ["#cfeadb", "#4fa57c", "#1c5b45"]][of % 3];
  return <svg className="photo" viewBox="0 0 90 60" preserveAspectRatio="xMidYMid slice"><path fill={sky} d="M0 0h90v60H0z" /><circle cx={62 - of * 14} cy="17" r="7" fill="#fff" /><path fill={far} d="m0 44 22-22 17 16 13-11 38 28v5H0z" /><path fill={near} d="M0 52c18-14 34-10 48-3s28 4 42-4v15H0z" /></svg>;
};

/** Every feature has a picture. Where the real app's window is shown, it is drawn as it is. */
const scenes: Record<string, () => ReactNode> = {
  // Read
  tabs: () => (
    <Win style={whole} files={["Trip to Lisbon.pdf", "Rental agreement.pdf", "Bread recipes.pdf"]} page="1 / 6">
      <div className="sheet" style={at(22, 4, 58, 70)}>
        <h4>Four days in Lisbon</h4>
        <div className="does-reveal" style={{ height: u(24) }}><Photo of={1} /></div>
        <p>Day one starts at the river. Take the old tram up the hill, get off too late, and walk back down through the narrow streets.</p>
        <p>The best view is behind the church, and it is free.</p>
      </div>
    </Win>
  ),
  search: () => (
    <Win style={whole} page="2 / 4" tool="Search">
      <div className="panel" style={{ width: u(30) }}>
        <div className="field"><Icon of="Search" size={1.8} />deposit</div>
        <p style={{ margin: `${u(1.2)} 0`, color: "var(--dim)" }}>1 of 3</p>
        <div className="row now"><span>The <b>deposit</b> is two months'</span><small>2</small></div>
        <div className="row"><span>keep part of the <b>deposit</b></span><small>2</small></div>
        <div className="row"><span>get the <b>deposit</b> back</span><small>4</small></div>
      </div>
      <div className="sheet" style={at(36, 4, 58, 70)}>
        <h4>Money</h4>
        <p>The rent is due on the first day of each month. The <Mark>deposit</Mark> is two months' rent.</p>
        <p>The owner can keep part of the <Mark n={1}>deposit</Mark> for repairs, and has to show the bills for it.</p>
        <p className="soft">Everything else comes back within 30 days.</p>
      </div>
    </Win>
  ),
  contents: () => (
    <Win style={whole} files={["Coffee machine manual.pdf"]} page="12 / 48">
      <div className="panel" style={{ width: u(32) }}>
        <div className="panel-tabs"><span className="b"><Icon of="Pages" /></span><span className="b on"><Icon of="Outline" /></span><span className="b"><Icon of="Search" /></span><span className="b"><Icon of="Note" /></span></div>
        {[["Before you start", 3], ["Your first coffee", 8], ["Cleaning", 12], ["When it leaks", 31], ["Parts", 40]].map(([name, page], i) => <div key={name} className={i === 2 ? "row now does-fade" : "row"}><span>{name}</span><small>{page}</small></div>)}
      </div>
      <div className="sheet does-go" style={{ ...at(38, 4, 56, 70), ...go(0, 60) }}>
        <h4>Cleaning</h4>
        <p>Once a week, take out the tray and rinse it with warm water. Nothing in this machine likes soap.</p>
        <Mini of="chart" style={{ width: u(20), marginInline: "auto" }} />
      </div>
    </Win>
  ),
  "dark-pages": () => {
    const page = (dark: boolean) => (
      <Win dark={dark} style={whole} files={["A long night.pdf"]} page="212 / 380">
        <div className="sheet" style={{ ...at(22, 4, 58, 70), ...(dark && { background: "#1b1d20", color: "#d9dde2" }) }}>
          <h4>Chapter 19</h4>
          <p>It was past two, and the lamp was the only light left in the street. She turned the page more quietly than she had to.</p>
          <p>Outside, somebody laughed and then remembered what time it was.</p>
          <p>One more chapter, she thought, and knew it was not true.</p>
        </div>
      </Win>
    );
    return <>{page(false)}<div className="does-reveal" style={{ position: "absolute", inset: 0, "--n": 1 } as CSSProperties}><div style={{ position: "absolute", inset: 0, clipPath: "polygon(52% 0, 100% 0, 100% 100%, 44% 100%)" }}>{page(true)}</div></div></>;
  },
  remembers: () => (
    <Win style={whole} files={["Coffee machine manual.pdf"]} page="31 / 48">
      <div className="sheet does-go" style={{ ...at(22, 4, 58, 70), ...go(0, 66) }}>
        <h4>When it leaks</h4>
        <p>First, switch it off. Then look under the tray: nine times out of ten it is only full.</p>
        <p>If the tray is empty, check the ring around the filter.</p>
      </div>
      <div className="chip does-pop" style={{ ...at(37, 57), ...nth(2) }}><Icon of="Document" />Page 31, where you stopped</div>
    </Win>
  ),
  "two-pages": () => (
    <Win style={whole} files={["Bread recipes.pdf"]} page="6 / 32">
      <div className="sheet does-go" style={{ ...at(8, 5, 42, 58), padding: u(4), ...go(8, 0) }}><h4>Slow bread</h4><p>500 g flour, 350 g water, 10 g salt, and a spoon of starter.</p><p>Stir it at night. Bake it in the morning.</p></div>
      <div className="sheet does-go" style={{ ...at(52, 5, 42, 58), padding: 0, ...go(-8, 0) }}><Photo of={1} /></div>
    </Win>
  ),

  // Pages
  reorder: () => (
    <Win style={whole} files={["Report.pdf"]} bar={<OrganizeBar />}>
      <Grid pages={["title", "chart", "text", "picture", "list", "text", "form", "text"]} left={11} change={{
        1: { className: "chosen does-lift", style: { ...go(43, 26.8), zIndex: 3 } },
        2: { className: "does-shift", style: go(-21.5, 0) },
        3: { className: "does-shift", style: go(-21.5, 0) },
        4: { className: "does-shift", style: go(64.5, -26.8) },
        5: { className: "does-shift", style: go(-21.5, 0) },
        6: { className: "does-shift", style: go(-21.5, 0) },
      }} />
      <Pointer className="does-go" style={{ ...at(42, 20), ...go(43, 26.8) }} />
    </Win>
  ),
  merge: () => (
    <>
      {([["Letter.pdf", "text", 0], ["Bills.pdf", "form", 1], ["Photo.jpg", "picture", 2]] as const).map(([name, of, i]) => (
        <div key={name} style={at(10, 8 + i * 22.5, 28)}>
          <Mini of={of} style={{ width: u(12.5) }} /><span className="label" style={at(15, 6.5)}>{name}</span>
        </div>
      ))}
      <svg viewBox="0 0 120 80" style={{ position: "absolute", inset: 0 }} fill="none" stroke="#ff8b7f" strokeWidth="0.7" strokeLinecap="round"><path d="M43 16c12 0 12 24 22 24M43 40h22M43 64c12 0 12-24 22-24" /></svg>
      <div className="stack does-pop" style={{ ...at(72, 17, 32), ...nth(1) }}><Mini of="picture" /><Mini of="form" /><Mini of="text" /></div>
      <span className="label" style={at(72, 66, 34)}>All of it.pdf</span>
    </>
  ),
  split: () => (
    <>
      <div className="does-go" style={go(5, 0)}><div className="stack" style={at(13, 17, 32)}><Mini of="chart" /><Mini of="list" /><Mini of="title" /></div><span className="label" style={at(13, 66, 34)}>Pages 1 to 12</span></div>
      <svg viewBox="0 0 120 80" style={{ position: "absolute", inset: 0 }}><path d="M60 8v64" stroke="#fff" strokeWidth="0.6" strokeDasharray="2 2" /></svg>
      <span className="b on does-pop" style={{ ...at(56.5, 36.5, 7, 7), borderRadius: "50%", background: "#fff", color: "#c2141b" }}><Icon of="Split" size={3.6} /></span>
      <div className="does-go" style={go(-5, 0)}><div className="stack" style={at(73, 17, 32)}><Mini of="text" /><Mini of="form" /><Mini of="picture" /></div><span className="label" style={at(73, 66, 34)}>Pages 13 to 30</span></div>
    </>
  ),
  turn: () => (
    <Win style={whole} files={["Scans.pdf"]} bar={<OrganizeBar on="RotateRight" />}>
      <Grid pages={["title", "picture", "text", "scan", "chart", "form", "list", "text"]} left={11} change={{
        1: { className: "chosen does-turn" }, 3: { className: "does-leave", style: nth(2) },
      }} />
    </Win>
  ),
  insert: () => (
    <Win style={whole} files={["Report.pdf"]} bar={<OrganizeBar on="DocumentAdd" />}>
      <Grid pages={["title", "text", null, "chart"]} left={11} width={15} />
      <span className="mini does-lift" style={{ ...at(54, 9, 15, 13), ...go(16, 36), zIndex: 3, overflow: "hidden" }}><Photo of={0} /></span>
      <Grid pages={["list", "form", "text", "text"]} left={11} top={31.8} />
      <Pointer className="does-go" style={{ ...at(62, 17), ...go(16, 36) }} />
    </Win>
  ),
  extract: () => (
    <Win style={whole} files={["Report.pdf"]} bar={<OrganizeBar on="Export" />}>
      <Grid pages={["title", "chart", "text", "picture"]} left={11} change={{ 1: { className: "chosen" }, 3: { className: "chosen" } }} />
      <div className="dialog does-pop" style={{ ...at(24, 32, 54, 26), ...nth(1), display: "flex", gap: u(3), alignItems: "center" }}>
        <div className="stack" style={{ position: "relative", width: u(14), height: u(19.8) }}><Mini of="text" style={{ display: "none" }} /><Mini of="picture" /><Mini of="chart" style={{ transform: "none" }} /></div>
        <div><b className="dialog-title">2 pages in a new file</b><p>The old file stays as it is.</p></div>
      </div>
    </Win>
  ),

  // Write
  highlight: () => (
    <Win style={whole} tool="Highlight" page="2 / 4">
      <div className="sheet" style={at(18, 4, 66, 70)}>
        <h4>Moving out</h4>
        <p>Tell the owner <Mark>three months before you leave</Mark>, in writing. An email is enough.</p>
        <p>Paint the walls <Mark as="under" n={2}>only if you changed the color</Mark>. <Mark as="struck" n={4}>The carpet has to be cleaned by a company.</Mark></p>
        <p>Hand over all keys, also the ones you had made yourself.</p>
      </div>
    </Win>
  ),
  draw: () => (
    <Win style={whole} files={["Garden plan.pdf"]} tool="Pen" page="1 / 1">
      <div className="sheet" style={at(14, 4, 74, 58)}>
        <h4>The garden</h4>
        <svg viewBox="0 0 63 40" style={{ width: "100%", overflow: "visible" }} fill="none" strokeLinecap="round" strokeLinejoin="round">
          <path d="M2 2h59v34H2zM2 14h18v22M40 2v12h21" stroke="#9aa3ae" strokeWidth="0.5" /><circle cx="50" cy="27" r="5" fill="#cfeadb" /><circle cx="30" cy="8" r="3.5" fill="#cfeadb" />
          <g className="does-sign" stroke="#e03131" strokeWidth="0.9"><path pathLength={1} d="M43 27c0-8 14-10 15-1s-13 11-15 3c-1-4 1-7 5-8" /></g>
          <g className="does-sign" style={nth(2)} stroke="#e03131" strokeWidth="0.9"><path pathLength={1} d="M29 32c4-1 7-2 12-3M38 26.5l3.5 2.3-2.4 3.2" /></g>
          <text className="does-fade" style={nth(3)} x="7" y="34" fontSize="3.2" fontWeight="600" fill="#e03131">Keep this tree</text>
        </svg>
      </div>
    </Win>
  ),
  text: () => (
    <Win style={whole} files={["Application.pdf"]} tool="Text" page="1 / 2">
      <div className="sheet" style={at(18, 4, 66, 70)}>
        <h4>Application</h4>
        <p className="blank">Name <span><span className="typed does-type" style={{ maxWidth: "100%" }}>Nora Lindqvist</span></span></p>
        <p className="blank">Why do you want to join? <span /></p>
        <p className="blank"><span><span className="typed does-type" style={{ ...nth(3), maxWidth: "100%" }}>I have a boat, and nobody to row with.</span></span></p>
      </div>
      <div className="chip" style={at(38, 50)}><b>Text</b><span>12</span><i style={{ width: u(2), height: u(2), borderRadius: "50%", background: "#60a5e8" }} /><i style={{ width: u(2), height: u(2), borderRadius: "50%", background: "#e03131" }} /></div>
    </Win>
  ),
  notes: () => (
    <Win style={whole} files={["First draft.pdf"]} tool="Note" page="3 / 9">
      <div className="sheet" style={at(8, 4, 60, 70)}>
        <h4>The lighthouse</h4>
        <p>The boat left at six. By seven, the coast was a thin line, and by eight there was only <span className="on-page marked">the noise of the engine</span>.</p>
        <p>Nobody had thought of bringing a map. It did not seem like the kind of trip that needs one.</p>
      </div>
      <div className="dialog does-pop" style={at(69, 20, 30)}><b>Tomas</b><p style={{ marginTop: u(0.4), color: "inherit" }}>Can we hear the sea here too? Otherwise I love it.</p></div>
      <span className="b does-pop" style={{ ...at(64.5, 22, 3.6, 3.6), background: "#ffe169" }}><Icon of="Note" size={2.2} /></span>
    </Win>
  ),
  forms: () => (
    <Win style={whole} files={["Registration.pdf"]} page="1 / 1">
      <div className="sheet" style={at(18, 4, 66, 70)}>
        <h4>Registration</h4>
        <div className="form">
          {["Nora", "Lindqvist", "14 Harbour Street", "Easton"].map((text, i) => <label key={text}>{["First name", "Last name", "Street", "City"][i]}<span className="box"><span className="typed does-type" style={{ ...nth(i * 1.4), maxWidth: "100%" }}>{text}</span></span></label>)}
        </div>
        <p style={{ display: "flex", alignItems: "center", gap: u(1.2) }}><span className="box does-press" style={{ ...nth(6), "--card": "#e5f1fb", display: "grid", placeItems: "center", width: u(3), height: u(3), padding: 0, background: "var(--accent)", color: "#fff" } as CSSProperties}><Icon of="Done" size={2.2} /></span>I would like a parking space</p>
      </div>
    </Win>
  ),
  sign: () => (
    <Win style={whole} tool="Sign" page="4 / 4">
      <div className="sheet" style={at(16, 4, 70, 58)}>
        <h4>Signatures</h4>
        <p>Both have read the agreement and get a copy of it.</p>
        <div className="lines" style={{ paddingTop: u(9) }}><span><Signature className="does-sign" style={{ position: "absolute", left: 0, bottom: "70%", width: u(25) }} />Nora Lindqvist</span><span>Tomas Berg</span></div>
      </div>
      <div className="dialog" style={at(50, 39, 40, 20)}>
        <div className="group" style={{ gap: u(0.8) }}>{["Draw", "Type", "Photo"].map((name, i) => <span key={name} className={i ? "answer" : "answer does"} style={{ minWidth: 0, flex: 1, height: u(3.4) }}>{name}</span>)}</div>
        <Signature style={{ width: u(27), margin: `${u(2)} auto 0` }} />
      </div>
    </Win>
  ),

  // Protect
  "black-out": () => (
    <Win style={whole} files={["Statement.pdf"]} tool="BlackOut" page="1 / 2">
      <div className="sheet" style={at(18, 4, 66, 70)}>
        <h4>Statement</h4>
        <p>On 3 May, <Mark as="black">Nora Lindqvist</Mark> of <Mark as="black" n={1}>14 Harbour Street</Mark> saw a green car leave the garage.</p>
        <p>She wrote down the number, <Mark as="black" n={2}>KL 40 217</Mark>, and called <Mark as="black" n={3}>555 0134</Mark>.</p>
        <p>The driver came back ten minutes later for his umbrella.</p>
      </div>
      <div className="chip does-pop" style={{ ...at(30, 55), ...nth(5) }}><Icon of="Search" />"Lindqvist": nothing found</div>
    </Win>
  ),
  password: () => (
    <Win style={whole} files={["Tax 2026.pdf"]} page="1 / 12">
      <div className="sheet" style={{ ...at(22, 4, 58, 70), filter: `blur(${u(0.9)})` }}><h4>Tax return</h4><p>Everything on this page is nobody's business but yours, and the tax office's, which already knows.</p><p>Keep this file for seven years.</p></div>
      <Dialog title="Tax 2026.pdf has a password." buttons={["Cancel", "Open"]} style={at(26, 15, 50)}>
        <div className="field" style={{ marginTop: u(2) }}><Icon of="Lock" size={1.8} /><span className="typed does-type" style={{ maxWidth: "100%", letterSpacing: "0.25em" }}>●●●●●●●●</span></div>
      </Dialog>
    </Win>
  ),
  signed: () => (
    <Win style={whole} files={["Contract, signed.pdf"]} page="1 / 3">
      <div className="sheet" style={at(22, 4, 58, 70)}><h4>Contract</h4><p>Signed by both sides on 2 March.</p><Lines><Signature style={{ position: "absolute", left: 0, bottom: "80%", width: u(19) }} /></Lines></div>
      <Dialog className="does-pop" title="This would break the signature" buttons={["Cancel", "Change it anyway"]} style={at(23, 18, 56)}>
        <p>The file has a digital signature that shows nobody changed it. After this change it is no longer valid.</p>
      </Dialog>
    </Win>
  ),
  scripts: () => (
    <Win style={whole} files={["Order form.pdf"]} page="1 / 1">
      <div className="sheet" style={at(18, 4, 66, 70)}>
        <h4>Order form</h4>
        <div className="form"><label>Name<span className="box">Nora Lindqvist</span></label><label>How many<span className="box">2</span></label></div>
      </div>
      <div className="chip does-leave" style={{ ...at(25, 38), background: "#5b2a86", opacity: 0.35, fontFamily: "ui-monospace, Consolas, monospace" }}>app.launchURL("...")</div>
      <div className="chip does-pop" style={{ ...at(44, 47), ...nth(3) }}><Icon of="BlackOut" />Scripts never run</div>
    </Win>
  ),

  // Change
  smaller: () => (
    <Win style={whole} files={["Holiday photos.pdf"]} page="1 / 24">
      <Dialog title="Make smaller" buttons={["Cancel", "Make smaller"]} style={at(20, 3, 62)}>
        <div style={{ display: "flex", gap: u(1), marginTop: u(1.6), height: u(17) }}>
          {["Before", "After"].map((name) => <div key={name} style={{ position: "relative", flex: 1, overflow: "hidden", borderRadius: u(0.6) }}><Photo of={0} /><span className="chip" style={{ ...at(1, 1), padding: `${u(0.4)} ${u(1)}`, fontSize: u(1.4) }}>{name}</span></div>)}
        </div>
        {[["Light", "For printing. Pictures stay sharp.", 74], ["Medium", "For screens and mail. The usual choice.", 34], ["Strong", "As small as it gets. Pictures get softer.", 16]].map(([name, about, part], i) => (
          <div key={name} className={i === 1 ? "choice now" : "choice"}><i /><span style={{ flex: 1 }}>{name}<small>{about}</small></span><span style={{ width: u(13), height: u(1), borderRadius: 99, background: "var(--over)" }}><span className="does-reveal" style={{ ...nth(i), width: `${part}%`, height: "100%", borderRadius: 99, background: "var(--accent)" }} /></span></div>
        ))}
      </Dialog>
    </Win>
  ),
  scans: () => (
    <Win style={whole} files={["Old letter, scanned.pdf"]} tool="Search" page="1 / 1">
      <div className="panel" style={{ width: u(28) }}><div className="field"><Icon of="Search" size={1.8} />harvest</div><p style={{ marginTop: u(1.2), color: "var(--dim)" }}>1 found</p></div>
      <div className="sheet" style={{ ...at(34, 6, 58, 70), transform: "rotate(-1.6deg)", background: "#e9e4d8", color: "#4b443a", fontFamily: "Georgia, serif", fontSize: u(2.1) }}>
        <p>Dear Anna,</p>
        <p>The <Mark n={3}>harvest</Mark> was better than last year, and the roof has held. Father says the winter will be mild, but he says that every time.</p>
        <p>Come in spring, when the road is dry.</p>
        <p>Your brother, Emil</p>
        <span className="does-scan" style={{ ...at(0, 0, 58, 0.4), margin: 0, background: "#005fb8", boxShadow: `0 0 ${u(3)} ${u(1)} rgb(0 95 184 / 0.5)`, "--y": u(66), opacity: 0 } as CSSProperties} />
      </div>
    </Win>
  ),
  "pictures-to-pdf": () => (
    <>
      {[0, 1, 2].map((i) => <div key={i} className="does-go" style={{ ...at(10, 9 + i * 21.5, 28, 18.5), ...go(-12, 0, i), overflow: "hidden", border: `${u(0.6)} solid #fff`, borderRadius: u(0.6) }}><Photo of={i} /></div>)}
      <span style={{ ...at(48, 36), color: "#ff8b7f" }}><Icon of="Right" size={8} /></span>
      {[2, 1, 0].map((i) => <div key={i} className="mini does-pop" style={{ ...at(66 + i * 7, 12 + i * 6, 32, 45), ...nth(i + 1), display: "grid", alignItems: "center", padding: u(2) }}><div style={{ height: u(18.5) }}><Photo of={2 - i} /></div></div>)}
    </>
  ),
  "pdf-to-pictures": () => (
    <>
      <div className="stack" style={at(11, 18, 32)}><Mini of="chart" /><Mini of="text" /><Mini of="title" /></div>
      <span style={{ ...at(49, 36), color: "#ff8b7f" }}><Icon of="Right" size={8} /></span>
      {(["title", "text", "chart"] as const).map((of, i) => (
        <div key={of} className="does-pop" style={{ ...at(63 + (i % 2) * 24, 8 + Math.floor(i / 2) * 34, 20, 30), ...nth(i), overflow: "hidden", border: `${u(0.7)} solid #fec4bc`, borderRadius: u(0.8), background: "#fff" }}><Mini of={of} style={{ boxShadow: "none" }} /><span className="chip" style={{ right: u(1), bottom: u(1), padding: `${u(0.3)} ${u(1)}`, fontSize: u(1.5) }}>Page {i + 1}</span></div>
      ))}
    </>
  ),
  print: () => (
    <>
      <div className="does-go" style={{ ...at(40, 4, 40), ...go(0, 24) }}><Mini of="title" /></div>
      <svg viewBox="0 0 120 80" style={{ position: "absolute", inset: 0 }}><path fill="#fec4bc" d="M22 42a5 5 0 0 1 5-5h66a5 5 0 0 1 5 5v26a5 5 0 0 1-5 5H27a5 5 0 0 1-5-5z" /><path fill="#91020d" d="M33 37h54v3.5H33z" /><rect x="30" y="58" width="60" height="25" rx="2" fill="#c2141b" /><circle cx="90" cy="48" r="2" fill="#c2141b" /></svg>
      <div style={{ ...at(35, 61, 50, 19), overflow: "hidden" }}><div className="does-go" style={go(0, -20, 1)}><Mini of="picture" /></div></div>
    </>
  ),
  "all-three": () => (
    <>
      <Win dark style={at(5, 4, 54, 40)} files={["Report.pdf"]} narrow bar={<OrganizeBar />}><Grid pages={["title", "chart", "text", "picture"]} width={9} gap={3.3} left={3.5} top={3} /></Win>
      <Win dark system="linux" style={at(63, 4, 52, 40)} files={["Registration.pdf"]} narrow><div className="sheet" style={{ ...at(8, 3, 36, 34), padding: u(3.4) }}><h4>Registration</h4><div className="form"><label>First name<span className="box">Nora</span></label><label>Last name<span className="box">Lindqvist</span></label></div></div></Win>
      <Win dark system="mac" style={at(29, 15, 64, 43)} tool="Sign" narrow><div className="sheet" style={at(9, 3, 46, 50)}><h4>Signatures</h4><p>Both have read the agreement.</p><Lines><Signature style={{ position: "absolute", left: 0, bottom: "80%", width: u(16) }} /></Lines></div></Win>
    </>
  ),
};

/**
 * A picture of the app. It is drawn here, until there is a file with its name in public/pictures: then that is shown
 * (see PICTURES.md). It only moves while it can be seen.
 */
export default function AppPicture({ id, playing = true, about = "" }: { id: string; playing?: boolean; about?: string }) {
  const ref = useRef<HTMLDivElement>(null);
  const [seen, setSeen] = useState(false);
  const file = (!playing && files[`${id}-still`]) || files[id];
  useEffect(() => {
    if (!ref.current) return;
    const watcher = new IntersectionObserver(([entry]) => setSeen(entry.isIntersecting));
    watcher.observe(ref.current);
    return () => watcher.disconnect();
  }, []);
  if (file) return <img src={`${import.meta.env.BASE_URL}pictures/${file}`} alt={about} width={1200} height={800} loading="lazy" decoding="async" />;
  return (
    <div ref={ref} className={`stage ${playing ? "" : "still"} ${seen ? "" : "unseen"} of-${id}`} role={about ? "img" : undefined} aria-label={about || undefined} aria-hidden={about ? undefined : true}>
      <div className="scene"><Backdrop />{scenes[id]()}</div>
    </div>
  );
}
