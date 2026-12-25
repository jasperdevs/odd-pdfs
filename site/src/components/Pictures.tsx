/** A real picture of the app. scripts/make-pictures.py makes them (see PICTURES.md). */
export default function AppPicture({ id, about = "" }: { id: string; about?: string }) {
  // Every Odd website has this one in the same place.
  const [place, width, height] = id === "all-three" ? ["assets/site", 2400, 1240] as const : ["pictures", 1200, 800] as const;
  return <img src={`${import.meta.env.BASE_URL}${place}/${id}.webp`} alt={about} width={width} height={height} loading="lazy" decoding="async" />;
}
