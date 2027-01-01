import Link from "@docusaurus/Link";
import useDocusaurusContext from "@docusaurus/useDocusaurusContext";
import HomepageFeatures from "@site/src/components/HomepageFeatures";
import Layout from "@theme/Layout";
import clsx from "clsx";
import { JSX } from "react";
import styles from "./index.module.css";

function HomepageHeader() {
  const { siteConfig } = useDocusaurusContext();
  return (
    <header className={clsx("hero hero--primary", styles.heroBanner)}>
      <div className="container">
        <h1 className="hero__title">{siteConfig.title}</h1>
        <p className="hero__subtitle">{siteConfig.tagline}</p>
        <div className={styles.buttons}>
          <Link className="button button--secondary button--lg" to="/docs/getting-started">
            Getting Started - 5min ⏱️
          </Link>
          &nbsp;&nbsp;
          <Link className="button button--secondary button--lg" to="/download">
            Download ⬇️
          </Link>
          &nbsp;&nbsp;
          <Link className="button button--secondary button--lg" to="https://demo.qdraw.nl">
            Live demo
          </Link>
        </div>
      </div>
    </header>
  );
}

export default function Home(): JSX.Element {
  const { siteConfig } = useDocusaurusContext();
  return (
    <Layout title="Self-hosted, open-source photo manager" description="Starsky is a free, open-source photo-management app to find, organize and edit your photo collection on macOS, Windows, Linux and Docker.">
      <HomepageHeader />
      <main>
        <HomepageFeatures />
        <section className="container padding-vert--lg">
          <h2>Explore the documentation</h2>
          <ul>
            <li><Link to="/docs/getting-started/docker/docker-compose">Install Starsky with Docker Compose</Link></li>
            <li><Link to="/docs/getting-started/desktop">Starsky desktop apps for macOS and Windows</Link></li>
            <li><Link to="/docs/features">All features: search, geotagging, import, publishing and more</Link></li>
            <li><Link to="/docs/features/metadata">IPTC, XMP and EXIF metadata compatibility</Link></li>
            <li><Link to="/docs/advanced-options">Advanced options: Web API and command-line tools</Link></li>
            <li><Link to="/docs/getting-started/troubleshooting">Troubleshooting checklists</Link></li>
          </ul>
        </section>
      </main>
    </Layout>
  );
}
