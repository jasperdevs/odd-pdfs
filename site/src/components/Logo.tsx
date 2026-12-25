import { LOGO, NAME, NAME_AT, NAME_BOX, NAME_O } from "./shapes";

/** The name in Oddface. The logo is its O. */
export const Name = () => (
  <svg className="name" viewBox={NAME_BOX} fill="currentColor" role="img" aria-label="OddPDFs">
    <path className="burst" fillRule="evenodd" d={NAME_O} />
    <path transform={NAME_AT} d={NAME} />
  </svg>
);

/** The logo alone, in the color of the text around it. */
export default function Logo() {
  return (
    <svg className="logo" viewBox="16 16 480 480" fill="currentColor" aria-hidden="true">
      <path fillRule="evenodd" d={LOGO} />
    </svg>
  );
}
