// Mirrors the .NET DTOs (enums are serialized as strings).

export type DeliveryStatus = 'Pending' | 'Assigned' | 'InTransit' | 'Delivered';
export type DriverAvailability = 'Available' | 'Unavailable';
export type UserRole = 'Dispatcher' | 'Supervisor' | 'Support';
export type Timeliness = 'OnTime' | 'AtRisk' | 'Late' | 'DeliveredOnTime' | 'DeliveredLate';
export type HistoryEventType = 'Created' | 'Assigned' | 'Reassigned' | 'Unassigned' | 'Handover' | 'StatusChanged';
export type BoardView = 'active' | 'delivered' | 'all';

export interface User {
  id: number;
  name: string;
  role: UserRole;
}

export interface Permissions {
  canDispatch: boolean;
  canManageDrivers: boolean;
  canHandover: boolean;
  canResetDemo: boolean;
}

export interface Me extends User {
  permissions: Permissions;
}

export interface DriverSummary {
  id: number;
  name: string;
  availability: DriverAvailability;
}

export interface Flag {
  code: string;
  label: string;
  severity: 'danger' | 'warning' | 'info';
}

export interface DeliveryActions {
  canAssign: boolean;
  canReassign: boolean;
  canHandover: boolean;
  canUnassign: boolean;
  canStartTrip: boolean;
  canMarkDelivered: boolean;
  driverChangeBlockedReason: string | null;
}

export interface Delivery {
  id: number;
  reference: string;
  destination: string;
  promisedAt: string;
  status: DeliveryStatus;
  statusLabel: string;
  driver: DriverSummary | null;
  createdAt: string;
  updatedAt: string;
  deliveredAt: string | null;
  version: number;
  timeliness: Timeliness;
  minutesToPromise: number;
  flags: Flag[];
  priority: number;
  actions: DeliveryActions;
}

export interface BoardSummary {
  late: number;
  atRisk: number;
  needsAttention: number;
  pending: number;
  assigned: number;
  inTransit: number;
  deliveredLast24h: number;
}

export interface Board {
  serverTime: string;
  summary: BoardSummary;
  deliveries: Delivery[];
}

export interface HistoryEntry {
  id: number;
  eventType: HistoryEventType;
  description: string;
  fromStatus: DeliveryStatus | null;
  toStatus: DeliveryStatus | null;
  fromDriverName: string | null;
  toDriverName: string | null;
  reason: string | null;
  performedBy: string;
  performedByRole: UserRole;
  occurredAt: string;
}

export interface Driver {
  id: number;
  name: string;
  phone: string | null;
  availability: DriverAvailability;
  availabilityChangedAt: string;
  activeDeliveries: number;
  version: number;
}

export type AssignMode = 'assign' | 'reassign' | 'handover';

export const TIMELINESS_LABELS: Record<Timeliness, string> = {
  OnTime: 'On time',
  AtRisk: 'At risk',
  Late: 'Late',
  DeliveredOnTime: 'Delivered on time',
  DeliveredLate: 'Delivered late',
};

export const ROLE_DESCRIPTIONS: Record<UserRole, string> = {
  Dispatcher: 'Assign, reassign and update delivery status',
  Supervisor: 'Everything a dispatcher can do + driver availability + in-transit handover',
  Support: 'Read-only: board and delivery history',
};
