import Head from "@docusaurus/Head";
import Link from "@docusaurus/Link";
import Layout from "@theme/Layout";
import { ReactElement } from "react";

export type ComparisonRow = {
  topic: string;
  other: string;
  starsky: string;
};

export type Faq = {
  question: string;
  answer: string;
};

export type AlternativePageProps = {
  /** Used in the <title>, keep it under 60 characters */
  title: string;
  /** Meta description, keep it under 160 characters */
  description: string;
  /** Path on the site, used for the canonical link */
  path: string;
  /** Name of the product that is compared, for the table header */
  otherName: string;
  heading: string;
  intro: ReactElement;
  /** Who should pick Starsky */
  chooseStarsky: string[];
  /** Be honest: when should you stay with the other product */
  chooseOther: string[];
  rows: ComparisonRow[];
  faqs: Faq[];
};

const siteUrl = "https://docs.qdraw.nl";

export default function AlternativePage(props: Readonly<AlternativePageProps>) {
  const faqSchema = {
    "@context": "https://schema.org",
    "@type": "FAQPage",
    mainEntity: props.faqs.map((faq) => ({
      "@type": "Question",
      name: faq.question,
      acceptedAnswer: { "@type": "Answer", text: faq.answer }
    }))
  };

  return (
    <Layout title={props.title} description={props.description}>
      <Head>
        <link rel="canonical" href={`${siteUrl}${props.path}`} />
        <script type="application/ld+json">{JSON.stringify(faqSchema)}</script>
      </Head>
      <main className="container margin-vert--lg">
        <h1>{props.heading}</h1>
        {props.intro}

        <p>
          <Link className="button button--primary button--lg" to="/download">
            Download Starsky
          </Link>
          &nbsp;&nbsp;
          <Link className="button button--secondary button--lg" to="https://demo.qdraw.nl">
            Try the live demo
          </Link>
        </p>

        <h2>Choose Starsky if</h2>
        <ul>
          {props.chooseStarsky.map((item) => (
            <li key={item}>{item}</li>
          ))}
        </ul>

        <h2>Stay with {props.otherName} if</h2>
        <ul>
          {props.chooseOther.map((item) => (
            <li key={item}>{item}</li>
          ))}
        </ul>

        <h2>
          Starsky compared to {props.otherName}
        </h2>
        <table>
          <thead>
            <tr>
              <th>Topic</th>
              <th>{props.otherName}</th>
              <th>Starsky</th>
            </tr>
          </thead>
          <tbody>
            {props.rows.map((row) => (
              <tr key={row.topic}>
                <td>{row.topic}</td>
                <td>{row.other}</td>
                <td>{row.starsky}</td>
              </tr>
            ))}
          </tbody>
        </table>
        <p>
          <small>
            Product details of {props.otherName} change over time. Check the official website of{" "}
            {props.otherName} for its current features and prices.
          </small>
        </p>

        <h2>Frequently asked questions</h2>
        {props.faqs.map((faq) => (
          <details key={faq.question} className="margin-bottom--sm">
            <summary>
              <strong>{faq.question}</strong>
            </summary>
            <p>{faq.answer}</p>
          </details>
        ))}

        <h2>Next steps</h2>
        <ul>
          <li>
            <Link to="/docs/getting-started">Getting started in 5 minutes</Link>
          </li>
          <li>
            <Link to="/docs/features">All Starsky features</Link>
          </li>
          <li>
            <Link to="/docs/features/metadata">How Starsky stores metadata in your files</Link>
          </li>
          <li>
            <Link to="/docs/getting-started/setup">Install the server (Docker, NAS, Raspberry Pi)</Link>
          </li>
        </ul>
      </main>
    </Layout>
  );
}
