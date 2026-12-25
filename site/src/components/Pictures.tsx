/** A real picture of the app, from public/pictures. scripts/make-pictures.py makes them (see PICTURES.md). */
export default function AppPicture({ id, about = "" }: { id: string; about?: string }) {
  return <img src={`${import.meta.env.BASE_URL}pictures/${id}.webp`} alt={about} width={1200} height={800} loading="lazy" decoding="async" />;
}
