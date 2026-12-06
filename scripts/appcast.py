#!/usr/bin/env python3
"""Adds a release to apple/appcast.xml, the feed Sparkle reads in the macOS app.

  scripts/appcast.py <version> <build> <download-url> <length> <ed-signature> <release-page>

<version> is what people see (0.1.2), <build> is CFBundleVersion, which
Sparkle compares. The newest items come first; only the last ten are kept.
"""
import email.utils
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

SPARKLE = 'http://www.andymatuschak.org/xml-namespaces/sparkle'
FEED = Path(__file__).resolve().parent.parent / 'apple' / 'appcast.xml'
KEEP = 10
MINIMUM_SYSTEM = '26.0'


def main():
    version, build, url, length, signature, page = sys.argv[1:7]
    ET.register_namespace('sparkle', SPARKLE)
    tree = ET.parse(FEED)
    channel = tree.getroot().find('channel')
    items = channel.findall('item')
    for old in items:
        if old.findtext(f'{{{SPARKLE}}}shortVersionString') == version:
            sys.exit(f'{version} is already in the feed')

    item = ET.Element('item')
    ET.SubElement(item, 'title').text = f'Hopdrop {version}'
    ET.SubElement(item, 'link').text = page
    ET.SubElement(item, 'pubDate').text = email.utils.formatdate(usegmt=True)
    ET.SubElement(item, f'{{{SPARKLE}}}version').text = build
    ET.SubElement(item, f'{{{SPARKLE}}}shortVersionString').text = version
    ET.SubElement(item, f'{{{SPARKLE}}}minimumSystemVersion').text = MINIMUM_SYSTEM
    ET.SubElement(item, 'enclosure', {
        'url': url,
        'length': length,
        'type': 'application/octet-stream',
        f'{{{SPARKLE}}}edSignature': signature,
    })

    for old in items:
        channel.remove(old)
    first = list(channel).index(channel.find('language')) + 1 if channel.find('language') is not None else len(channel)
    for i, it in enumerate([item] + items[:KEEP - 1]):
        channel.insert(first + i, it)
    ET.indent(tree, space='  ')
    with open(FEED, 'wb') as f:
        f.write(b'<?xml version="1.0" encoding="utf-8"?>\n')
        f.write(b'<!-- Hopdrop for macOS updates, read by Sparkle in the app. Written by\n'
                b'     .github/workflows/release-macos.yml through scripts/appcast.py: don\'t edit by hand. -->\n')
        tree.write(f, encoding='utf-8', xml_declaration=False)
        f.write(b'\n')
    print(f'added {version} (build {build}) to {FEED}')


if __name__ == '__main__':
    main()
