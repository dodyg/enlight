# SCORM 2004 4th Edition schemas

Unchanged copies, downloaded on 2026-12-30 from ADL's
[SCORM 2004 4th Edition test suite](https://github.com/adlnet/SCORM-2004-4ed-Test-Suite/tree/master/software_development/xml/xsd).
The repository states no licence. The IMS file carries an IMS Global Learning Consortium copyright. Check the terms
before distributing the application or its packages.

They travel with each package and validate its manifest. The sequencing and navigation schemas are not included,
because the manifest uses neither. `imscp_v1p1.xsd` imports the XML namespace from a w3.org address, which is not
fetched: `xml.xsd` is read first.

| File | SHA-256 |
| --- | --- |
| `adlcp_v1p3.xsd` | `87cefec31b160a1ecc9ffd1475bee6cb0e2d71b2bcd76ba1a08df0ac90cf8f7d` |
| `imscp_v1p1.xsd` | `37d9a70b8b9b0303cdee1af5839fe8b32c2724c39d8124e714af650da4a08cdb` |
| `xml.xsd` | `95907dad3dea7debdd26bddeab77e3946b95370329994beefa74253be105c3e2` |
