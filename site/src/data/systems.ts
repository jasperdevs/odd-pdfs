export type System = "Windows" | "Mac" | "Linux";

const agent = navigator.userAgent;

/** The visitor's system, or nothing on a phone. */
export const here: System | undefined = /Android|iPhone|iPad/i.test(agent) ? undefined
  : /Windows/i.test(agent) ? "Windows" : /Macintosh/i.test(agent) && navigator.maxTouchPoints < 2 ? "Mac" : /Linux|X11/i.test(agent) ? "Linux" : undefined;

export const systems = ["Windows", "Mac", "Linux"] as const;

/** Every Mac tells websites it has Intel, so there nobody knows. */
export const processor = here === "Mac" ? undefined : /arm64|aarch64/i.test(agent) ? "arm64" : "x64";
