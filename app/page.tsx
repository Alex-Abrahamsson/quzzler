import Link from "next/link";
import ApiConnectionTest from "./components/ApiConnectionTest";
import FirebaseConnectionStatus from "./components/FirebaseConnectionStatus";
import styles from "./page.module.scss";

export default function Home() {
  return (
    <main className={styles.page}>
      <section className={styles.intro}>
        <p className={styles.eyebrow}>QUIZKVÄLL PÅ STORBILD</p>
        <h1 className={styles.title}>Quzzler</h1>
        <p className={styles.description}>
          Samla alla framför TV:n och låt mobilen bli spelkontrollen.
        </p>
        <div className={styles.preview} aria-label="Spelupplägg">
          <span>TV:n visar frågan</span>
          <span className={styles.connector} aria-hidden="true">
            ···
          </span>
          <span>Mobilen blir kontrollen</span>
        </div>
        <div className={styles.actions}>
          <Link className={styles.action} href="/tv">
            Starta på TV
          </Link>
          <Link className={styles.action} href="/join">
            Gå med från mobilen
          </Link>
        </div>
        <ApiConnectionTest />
        <FirebaseConnectionStatus />
      </section>
    </main>
  );
}
