# ISAPI evidence • 2026-12-30

The [integration overview](https://www.hikvision.com/content/dam/hikvision/vn/webinar/Thang3_Hikvision_Tich_Hop_He_Thong_Overview-of-3rd-Party-Integration.pdf#page=9) shows GET /ISAPI/System/deviceInfo and XML DeviceInfo. The [Web 3.0 programming guide](https://open.hikvision.com/fileserver/resourcedocsonline/Web3.0_%E6%8E%A7%E4%BB%B6%E5%BC%80%E5%8F%91%E5%8C%85%E7%BC%96%E7%A8%8B%E6%8C%87%E5%8D%97_20201102162751.pdf#page=15) identifies model, serialNumber and firmwareVersion. The [access control pass-through reference](https://open.hikvision.com/hardware/v2/08%E5%8D%8F%E8%AE%AE%E9%80%8F%E4%BC%A0/%E6%98%8E%E7%9C%B8%E9%97%A8%E7%A6%81.html) §5 documents POST /ISAPI/AccessControl/AcsEventTotalNum?format=json, major/minor zero for all, picEnable false and AcsEventTotalNum.totalNum. These narrow examples do not establish a target-specific event list or firmware contract.

## Product evidence

Each source applies to the named variant or family only. U means unknown. Suffixes and series manuals do not qualify the base identifier. Dates on datasheets are not firmware versions.

| Candidate | Manufacturer listing | ISAPI | Controller evidence |
|---|---|---|---|
| DS-K1A340 | [DS-K1A340WX](https://www.hikvision.com/en/products/Access-Control-Products/terminals/face-recognition-terminal/ds-k1a340wx/) | Listed | U |
| DS-K1A850 | [DS-K1A8503MF v1.3 2020-06-02](https://www.hikvision.com/content/dam/hikvision/products/S000000001/S000000080/S000000098/S000000099/OFR000128/M000039773/Data_Sheet/DS-K1A8503MF-Fingerprint-Time-Attendance-Terminal_Datasheet_V1.3_20200602.pdf#page=1) | Listed | U |
| DS-K1A802 | [DS-K1A802AMF-B v1.0 2020-07-02](https://www.hikvision.com/content/dam/hikvision/products/S000000001/S000000080/S000000098/S000000102/OFR000127/M000039737/Data_Sheet/DS-K1A802AMF-B-Fingerprint-Time-Attendance-Terminal_Datasheet_V1.0_20200702.pdf#page=1) | Listed | U |
| DS-K1T804 | [DS-K1T804 series manual 1.2.1 2022-11-17](https://www.hikvision.com/content/dam/hikvision/products/S000000001/S000000080/S000001175/S000001235/OFR001795/M000009433/Data_Sheet/UD14796B-B_DS-K1T804-Series-Fingerprint-Access-Control-Terminal_User-Manual_1.2.1_20221117.PDF#page=17) | Listed | U |
| DS-K1T320 | [DS-K1T320 series manual V2.1 2023-11-10](https://www.hikvision.com/content/dam/hikvision/products/S000000001/S000000080/S000000103/S000000107/OFR000141/M000059157/User_Manual/UD28901B-C_Baseline_DS-K1T320-Series-Face-Recognition-Terminal_User-Manual_V2.1_20231110.PDF#page=15) | Listed | U |
| DS-K1T341 | [DS-K1T341A series manual V3.3 2023-08-02](https://www.hikvision.com/content/dam/hikvision/products/S000000001/S000000080/S000000103/S000000107/OFR000141/M000039878/User_Manual/UD17594B-E_Baseline_DS-K1T341A-Series-Face-Recognition-Terminal_User-Manual_V3.3_20230802.pdf#page=14) | Listed | U |
| DS-K1T342 | [DS-K1T342EFWX-E1](https://www.hikvision.com/en/products/Access-Control-Products/terminals/face-recognition-terminal/ds-k1t342efwx-e1/) | Listed | U |
| DS-K1T343 | [DS-K1T343EFWX](https://www.hikvision.com/korean/products/Access-Control-Products/terminals/face-recognition-terminal/ds-k1t343efwx/) | Listed | U |
| DS-K1T642 | [DS-K1T642EF 2023-12-27](https://assets.hikvision.com/prd/public/all/doc/m000039847/DS-K1T642EF_Datasheet_20231227.pdf#page=1) | Listed | U |
| DS-K1T671 | [DS-K1T671MF-L](https://www.hikvision.com/content/dam/hikvision/products/S000000001/S000000080/S000000103/S000000105/OFR000135/M000061576/Data_Sheet/DS-K1T671MF-L.pdf#page=2) | Listed | U |
| DS-K1T673 | [DS-K1T673DBWFX](https://pro-av.hikvision.com/mena-en/products/Access-Control-Products/Face-Recognition-Terminals/Pro-Series/ds-k1t673dbwfx/) | Listed | U |
| DS-K2601 | [DS-K2601-G](https://www.hikvision.com/en/products/Access-Control-Products/Controllers/access-controller/ds-k2601-g/) | Listed | G variant |
| DS-K2602 | [DS-K2602-G](https://www.hikvision.com/en/products/Access-Control-Products/Controllers/access-controller/ds-k2602-g/) | Listed | G variant |
| DS-K2604 | [DS-K2604-G V1.0 2022-09-19](https://assets.hikvision.com/prd/public/all/doc/m000044678/DS-K2600-G-Series-Access-Controller_Datasheet_V1.0_20220919.pdf#page=1) | Listed | G variant |
| DS-K2801 | [DS-K2801](https://assets.hikvision.com/prd/public/all/doc/m000001515/UD06313B_Spec-of-DS-K2800-Access-Controller_V2.0_20220919.pdf#page=1) | U | 1 doors |
| DS-K2802 | [DS-K2802](https://assets.hikvision.com/prd/public/all/doc/m000001515/UD06313B_Spec-of-DS-K2800-Access-Controller_V2.0_20220919.pdf#page=1) | U | 2 doors |
| DS-K2804 | [DS-K2804](https://assets.hikvision.com/prd/public/all/doc/m000001515/UD06313B_Spec-of-DS-K2800-Access-Controller_V2.0_20220919.pdf#page=1) | U | 4 doors |
| DS-K2700 | [DS-K2700 master](https://www.hikvision.com/cis/products/Access-Control-Products/Controllers/access-controller/ds-k2700/) | U | Master, up to 128 doors |
| DS-K27M01 | [DS-K27M01 distributed](https://www.hikvision.com/content/dam/hikvision/products/S000000001/S000000080/S000000108/S000000110/OFR000144/M000001518/Data_Sheet/Spec-of-DS-K2700-Series-Main-and-Distributed-Access-Controller_20201119.pdf#page=1) | U | 1 doors |
| DS-K27M02 | [DS-K27M02 distributed](https://www.hikvision.com/content/dam/hikvision/products/S000000001/S000000080/S000000108/S000000110/OFR000144/M000001517/Data_Sheet/Spec-of-DS-K2700-Series-Main-and-Distributed-Access-Controller_20201119.pdf#page=1) | U | 2 doors |
| DS-K27M04 | [DS-K27M04 distributed](https://www.hikvision.com/content/dam/hikvision/products/S000000001/S000000080/S000000108/S000000110/OFR000144/M000001518/Data_Sheet/Spec-of-DS-K2700-Series-Main-and-Distributed-Access-Controller_20201119.pdf#page=1) | U | 4 doors |

For each row HCNetSDK applicability, authentication, HTTPS, history retrieval, subscription, user operations, exact firmware and enrollment contracts remain independently unverified. No model-specific SDK initialization, hardware test, physical event retrieval, permission deployment or safety qualification. Generic fixtures and two separate read-only message examples cannot change those classifications.
