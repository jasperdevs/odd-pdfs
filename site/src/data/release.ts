import state from "./release.json";
import type { System } from "./systems";

/**
 * Whether there is something to download. Set "released" in release.json to true once the first release is on GitHub:
 * the buttons, the downloads page, llms.txt and what search engines read all follow from it.
 */
export const released: boolean = state.released;

export const repo = "https://github.com/jasperdevs/odd-pdfs";
/** One server for all apps of the family. Bugs still go to the issues. */
export const discord = "https://discord.gg/SbqR2C2wBC";

const newest = `${repo}/releases/latest/download/App-OddPDFs-`;
export type Download = { system: System; name: string; processor: "x64" | "arm64"; url: string };
export const downloads: Download[] = [
  { system: "Windows", name: "Windows (x64)", processor: "x64", url: `${newest}Setup-x64.exe` },
  { system: "Windows", name: "Windows (Arm64)", processor: "arm64", url: `${newest}Setup-arm64.exe` },
  { system: "Mac", name: "Mac (Apple silicon)", processor: "arm64", url: `${newest}Mac-arm64.dmg` },
  { system: "Mac", name: "Mac (Intel)", processor: "x64", url: `${newest}Mac-x64.dmg` },
  { system: "Linux", name: "Linux (x64)", processor: "x64", url: `${newest}Linux-x64.AppImage` },
  { system: "Linux", name: "Linux (Arm64)", processor: "arm64", url: `${newest}Linux-arm64.AppImage` },
];
