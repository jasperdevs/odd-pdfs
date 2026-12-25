import { LOGO, NAME, NAME_BOX, O } from "./shapes";

/** The name in the letters drawn for it. The logo is its O. */
export const Name = () => (
  <svg className="name" viewBox={NAME_BOX} fill="currentColor" role="img" aria-label="OddPDFs">
    <g transform={O}><path className="burst" fillRule="evenodd" d={LOGO} /></g>
    <path fillRule="evenodd" d={NAME} />
  </svg>
);

/** A page that goes off like a flash, in the color of the text around it. */
export default function Logo() {
  return (
    <svg className="logo" viewBox="16 16 480 480" fill="currentColor" aria-hidden="true">
      <path fillRule="evenodd" d={LOGO} />
    </svg>
  );
}
