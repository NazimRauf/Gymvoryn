# Dahua HTTP/CGI research

Research reviewed 2026-12-30. Sources below are official Dahua pages or hosted Dahua documents. Product listings and datasheets establish only the displayed product facts. They do not establish an API contract.

## Model evidence

| Candidate | Official evidence | What it establishes | Network API contract |
|---|---|---|---|
| ASA1222E | [Dahua product page](https://www.dahuasecurity.com/ceen/products/network-products/explosion-proof-%26-anti-corrosion/Time-Attendance/ASA1222E), datasheet dated 2023-02-22 | 2,000 fingerprints, 1,000 passwords, 100,000 attendance records, USB import/export, local attendance | Unknown |
| ASA1222G | [ASA1222G / ASA1222G-D product page](https://www.dahuasecurity.com/tr/products/All-Products/Access-Control--Time-Attendance/Time-Attendance/ASA1222G--ASA1222G-D), datasheet dated 2019-06-04 | Standalone attendance statistics, network attendance wording, USB import/export. Page covers G and G-D variants | Exact G variant API unknown |
| ASA2212A | [Dahua product page](https://www.dahuasecurity.com/ceen/products/Access-Control/Time-Attendance/ASA2212A), datasheet dated 2019-08-21 | Attendance terminal, exit input and relay output. Datasheet also identifies Ethernet and SmartPSS | API unknown |
| ASI3213G-MW | [Dahua product page](https://www.dahuasecurity.com/id/products/Access-Control/Standalone/ASI3213G-MW), datasheet dated 2020-06-08 | Ethernet, local door-lock control and access terminal hardware | API unknown |
| ASI6213J-MW | [Dahua product page](https://www.dahuasecurity.com/in/products/network-products/explosion-proof-%26-anti-corrosion/ai/standalone/asi6213j-mw), datasheet dated 2020-07-18 | Access terminal, Ethernet and local storage; also listed as discontinued in some regions | API unknown |
| ASI6214J-MFW | [Dahua product page](https://www.dahuasecurity.com/products/Access-ControlTime-Attendance/AI/Standalone/ASI6214J-MFW), datasheet dated 2020-07-18 | Access terminal, web configuration, local lock control | Web interface is not a documented integration API |
| ASI7213X | [Dahua discontinued product page](https://previous.dahuasecurity.com/products/All-Products/Discontinued-Products/Access-Control/ASI7213X), datasheet dated 2020-09-29 | Face access terminal, local lock, 300,000 records and Ethernet protocols | API unknown |
| ASI7213X-V1 | Exact candidate variant not verified. Nearby official listing is ASI7213X-V1-T1 | No exact candidate claim made | Unknown |
| ASI8213Y-V3 | [Dahua product page](https://www.dahuasecurity.com/es/products/Access-Control/AI/Standalone/ASI8213Y-V3), datasheet dated 2019-11-29 | Face terminal, Ethernet, local lock and record capacity | API unknown |
| ASC1202B | Candidate has no suffix. Official evidence located for ASC1202B-S and ASC1202B-D variants only | Related variants are network access controllers. No capability transferred to unsuffixed candidate | Unknown |
| ASC1202B-S | [Dahua discontinued product page](https://www.dahuasecurity.com/uk/products/discontinued-products/access-control/asc1202b-s), datasheet dated 2019-11-27 | Two-door controller variant, readers, relay and schedules | API unknown |
| ASC1204B | Exact candidate model page not verified | Unknown | Unknown |
| ASC2202B | Candidate has no suffix. Official evidence located for ASC2202B-S and ASC2202B-D | Related variants are network controllers. Exact candidate applicability unknown | Unknown |
| ASC2204B | Candidate has no suffix. Official evidence located for ASC2204B-S | Related S variant is a four-door network controller | Unknown |
| ASC3202B | [Dahua product page](https://www.dahuasecurity.com/be/products/Access-Control/Access-Control/Controllers/ASC3202B), datasheet dated 2023-11-08 | Ethernet controller, access records and controller functions | API unknown |
| ASC3204B | Exact candidate model page not verified | Unknown | Unknown |
| ASC4204 | Exact candidate model page not verified | Unknown | Unknown |

The supplied [ASA1222EL datasheet](https://material.dahuasecurity.com/uploads/cpq/prm-os-srv-res/smart/datasheetzipfiles/ASA1222EL_datasheet_20230222.pdf) uses an EL filename, while Dahua’s product page and linked document identify ASA1222E. Regional ASA1222EL listing metadata also references the ASA1222E datasheet. Treat this as related evidence, not proof that every E/EL unit has identical hardware or firmware. USB export on ASA1222E does not prove network event retrieval.

The supplied [2016 Dahua document](https://material.dahuasecurity.com/download/20160506dzktwh.pdf) is retained for further review. No endpoint, authentication flow, event format or subscription contract has been verified from it in this research pass.

## Protocol and SDK boundary

The reviewed product pages do not document sufficient HTTP/CGI request contracts for implementation. Some pages mention Ethernet, web configuration, network attendance, or generic supported network protocols. Those claims do not specify an integration endpoint, method, authentication scheme, HTTPS behavior, response schema, event pagination or subscription mechanism.

The official [Dahua Partner Alliances knowledge base](https://depp.dahuasecurity.com/knowledgeBase) lists NetSDK 3.061 packages dated 2026-12-07, including C# Windows Win32 and Win64 entries (the indexed entry is `General_NetSDK_ChnEng_C#_Win64_IS_V3.061.0000001.0.R.260828`). The listing establishes availability in the partner portal, not unrestricted acquisition, redistribution, or commercial rights. Detailed docs/downloads require portal access. No package was downloaded and no native code was executed. Exact native dependencies, API references, sample applicability and licensing remain unverified. NetSDK remains unavailable in Gymvoryn. The adapter remains documentation-pending for HTTP and rejects operations.

## Implementation boundary

The stored HTTP selection is inventory metadata. It permits ASC logical planning only and supplies no URI, method, authentication scheme or port default. Before a transport can be evaluated, obtain the official contract for each model and firmware, including event identity, pagination, clock semantics and error behavior. Test against offline contract fixtures before any separately authorized hardware work.
