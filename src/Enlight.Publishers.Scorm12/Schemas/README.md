# SCORM 1.2 schemas

Unchanged copies, downloaded on 2026-12-30 from ADL's
[SCORM-to-TLA-Roadmap](https://github.com/adlnet/SCORM-to-TLA-Roadmap/tree/master/examples/RosesCourseConversion/RosesSCORM1.2Original)
repository. It is an example folder, not a schema release, and the repository states no licence. The IMS files carry
an IMS Global Learning Consortium copyright. Check the terms before distributing the application or its packages.

All four travel with each package. Manifests are validated against three:

- `ims_xml.xsd` declares the reserved XML namespace as its default namespace, which .NET refuses. The publisher
  removes that declaration from the copy it validates with.
- `imsmd_rootv1p2p1.xsd` is not used: .NET rejects it as ambiguous (Unique Particle Attribution), and the
  manifest holds no IMS metadata.

| File | SHA-256 |
| --- | --- |
| `adlcp_rootv1p2.xsd` | `166397a1f52585caac857228cf2b10085a5d07c0612a3d55cb3ed108ce8b028a` |
| `ims_xml.xsd` | `9d2106a5edb2f4963277c94ba02c62d4e1fcb51ae2630e7c387316a90a41a0ce` |
| `imscp_rootv1p1p2.xsd` | `e45606348d7f517874d70ec102796526a63a85e54a4a1db5e6a5944449674d31` |
| `imsmd_rootv1p2p1.xsd` | `83879be70d6bdff1d8788d4efcb12d51380de1b242f1a2a16e271a040dce8a5d` |
