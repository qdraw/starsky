import AlternativePage from "@site/src/components/AlternativePage";

export default function ApplePhotosAlternative() {
  return (
    <AlternativePage
      title="Apple Photos Alternative for Mac and Windows"
      description="Starsky is a free, open-source photo manager for macOS, Windows, Linux and Docker. Photos stay in folders with tags in the files. Compare it with Apple Photos."
      path="/alternatives/apple-photos"
      otherName="Apple Photos"
      heading="An alternative to Apple Photos that works with your folders"
      intro={
        <p>
          Apple Photos is built into macOS, iOS and iPadOS. Starsky is a free, open-source photo
          manager that works on macOS, Windows, Linux and Docker, and keeps your photos in plain
          folders. Tags, descriptions and locations are stored in the files (IPTC, XMP and EXIF), so
          other tools can read them too.
        </p>
      }
      chooseStarsky={[
        "You use more than macOS: Windows, Linux or a NAS",
        "You want to keep your own folder structure on disk",
        "You want metadata stored in the files, not only in a library database",
        "You want to access the library from any browser on your network",
        "You want a free, open-source (MIT) application"
      ]}
      chooseOther={[
        "You want photos synced with iCloud between your Apple devices",
        "You want face recognition and automatic memories: Starsky has no AI tagging or face recognition",
        "You want a native app on iPhone: Starsky has a web interface (PWA), not a native iOS app"
      ]}
      rows={[
        {
          topic: "Platforms",
          other: "macOS, iOS, iPadOS",
          starsky: "macOS and Windows desktop apps, Docker, Linux, Raspberry Pi, NAS"
        },
        {
          topic: "Storage",
          other: "A Photos library, optionally synced with iCloud",
          starsky: "Your own folders, no copy into a library"
        },
        {
          topic: "Metadata",
          other: "Managed in the library",
          starsky: "IPTC/XMP/EXIF written in your files, changes made in other tools are picked up"
        },
        {
          topic: "RAW and JPEG pairs",
          other: "Supported by the app",
          starsky: "Grouped in a stack by filename; all files stay on disk"
        },
        {
          topic: "Access from other devices",
          other: "Through iCloud on Apple devices",
          starsky: "Any browser, when you run the server"
        },
        {
          topic: "Geotagging",
          other: "Edit locations in the app",
          starsky: "Edit on a map, sync GPX tracks from a GPS device or app"
        },
        {
          topic: "Bulk edit",
          other: "Supported",
          starsky: "Bulk tags, rename by date and time, time zone shift"
        },
        {
          topic: "Price",
          other: "Included with Apple devices, iCloud storage is paid beyond the free quota",
          starsky: "Free and open source (MIT)"
        }
      ]}
      faqs={[
        {
          question: "Can I use Starsky on my Mac?",
          answer:
            "Yes. There is a native macOS app that starts the Starsky server for you, and you can also run Starsky on a server with Docker and open it in a browser."
        },
        {
          question: "Can Starsky open my Apple Photos library?",
          answer:
            "Starsky works with folders of photos, not with the Photos library package. Export your originals from Apple Photos to a folder, then point Starsky at that folder."
        },
        {
          question: "Does Starsky work on Windows?",
          answer:
            "Yes. There is a Windows desktop app, and the server also runs on Windows as a service or in Docker."
        },
        {
          question: "Are my tags readable in other programs?",
          answer:
            "Yes. Starsky writes tags, descriptions and locations to the IPTC, XMP and EXIF metadata in your files, which other photo tools can read."
        }
      ]}
    />
  );
}
