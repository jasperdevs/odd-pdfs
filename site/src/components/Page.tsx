import type { ReactNode } from "react";
import { Backdrop, HeaderPicture, type HeaderPattern } from "./Patterns";

const backdrops = { downloads: "low", donate: "left", privacy: "peek", compare: "peek", missing: "roll" } as const;

export function PageHeader({ title, big, pattern, action, children }: { title: string; big?: boolean; pattern: HeaderPattern; action?: ReactNode; children: ReactNode }) {
  return (
    <header className="page-header">
      <Backdrop of={backdrops[pattern]} />
      <div>
        <h1 className={big ? "big-word" : undefined}>{title}</h1>
        <p>{children}</p>
        {action}
      </div>
      <HeaderPicture of={pattern} />
    </header>
  );
}
