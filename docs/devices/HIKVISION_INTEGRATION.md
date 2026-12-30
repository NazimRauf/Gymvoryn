# Hikvision

The [DS-K1T804 series datasheet](https://www.hikvision.com/content/dam/hikvision/products/S000000001/S000000080/S000000098/S000000102/OFR000133/M000039822/Data_Sheet/DS-K1T804-Series-Access-Control-Terminal_Datasheet_V1.2_20191028.PDF#page=2) V1.2 dated 2019-10-28 lists F, MF and EF variants with fingerprint capacity. Terminal Linux does not establish host SDK support. ISAPI and HCNetSDK applicability and event subscriptions require exact variant documentation.

## Phase 10E

Use the [model register](HIKVISION_ISAPI_RESEARCH.md) for scope. The universal adapter accepts planning only. Internal HTTPS tests cover device identity and an aggregate count. No runtime connection is dispatched. See [events](HIKVISION_EVENT_PROCESSING.md), [controllers](HIKVISION_CONTROLLER_GUIDE.md), [security](../security/HIKVISION_SECURITY.md) and [SDK gate](HIKVISION_HCNETSDK_SETUP.md).
