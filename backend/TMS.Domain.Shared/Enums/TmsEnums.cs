namespace TMS.Domain.Shared;

// ---------- Enums (PRD 表 3-2 / 表 4-3 / 表 4-5) ----------

public enum OrderStatus { Draft, PendingReview, Approved, Cancelled, Closed }
public enum WaybillStatus { PendingDispatch, Dispatched, PickedUp, InTransit, Signed, PodReceived, Settled, Cancelled, Exception }
public enum ExceptionStatus { Pending, Processing, Closed, Escalated }
public enum ExceptionLevel { P1, P2, P3 }
public enum ExceptionType { Delay, Deviation, CargoDamage, Rejection, VehicleFailure }
public enum StatementStatus { Draft, PendingConfirm, Disputed, Confirmed, Paid }
public enum CarrierStatus { Pending, Active, Suspended, Expired }
public enum UserRole { Customer, Dispatcher, Carrier, Driver, Finance, Admin }
public enum NodeType { Pickup, Departure, Transit, Arrival, Signed }
public enum FeeType { LineFlat, Weight, Mileage, Waiting, Tiered }
public enum AttachmentKind { PickupProof, NodeProof, ExceptionPhoto, PodPhoto }

// ---------- P1 Enums (PRD V1.5 增补：TRK / INT) ----------
public enum WarningType { Stay, OverSpeed, Deviation }
public enum WarningStatus { Open, Acknowledged, Resolved }
public enum IntegrationSystem { ERP, WMS, GPS, Finance }
public enum IntegrationDirection { Inbound, Outbound }
public enum IntegrationStatus { Success, Failed, Retrying, FinalFailed }

// ---------- P1 剩余项 Enums (一期增强补齐：DIS-04 / TRK-01 / TRK-02 / FIN-02 / RPT-05) ----------
public enum GeofenceEvent { Enter, Exit }
public enum SubscriptionFrequency { Daily, Weekly, Monthly }
public enum SubscriptionStatus { Active, Paused }

// ---------- P2 二期 Enums (PRD V2.0 增补：绩效 / 发票 / 总账) ----------
public enum PerformanceGrade { A, B, C, D }
public enum InvoiceStatus { Draft, Issued, Void }
public enum LedgerSyncStatus { Pending, Success, Failed }
