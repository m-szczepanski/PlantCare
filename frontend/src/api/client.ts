import type { CareTask, CareTaskType, Dashboard, Device, DeviceInput, HealthCheckEntry, HealthStatus, ImportResult, Insights, JournalEntry, NotificationTestResult, Plant, PlantInput, PlantNote, PlantProfile, PlantProfileInput, Room, RoomInput, SoilTypeOption, StatusInfo, VacationInfo, VacationInput, WaterDetails, WateringCheckResult, WateringLogEntry } from "./types";
import { apiHeaders, API_BASE_URL } from "./headers";

export interface HealthResponse {
  status: string;
}

export class ApiError extends Error {
  readonly status: number;
  readonly detail?: string;
  readonly errors?: Record<string, string[]>;

  constructor(
    status: number,
    message: string,
    detail?: string,
    errors?: Record<string, string[]>,
  ) {
    super(message);
    this.name = "ApiError";
    this.status = status;
    this.detail = detail;
    this.errors = errors;
  }
}

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(`${API_BASE_URL}${path}`, {
    ...init,
    headers: {
      ...apiHeaders(),
      ...(typeof init?.body === "string" ? { "Content-Type": "application/json" } : {}),
      ...init?.headers,
    },
  });
  return unwrap<T>(response, path);
}

async function unwrap<T>(response: Response, path: string): Promise<T> {
  if (response.status === 204) {
    return undefined as T;
  }

  const text = await response.text();
  const body = text ? safeParse(text) : null;

  if (!response.ok) {
    const errorBody = body as { detail?: string; errors?: Record<string, string[]> } | null;
    const detail = errorBody?.detail ?? firstValidationMessage(errorBody);
    throw new ApiError(
      response.status,
      `Request to ${path} failed (${response.status})`,
      detail,
      errorBody?.errors,
    );
  }

  return body as T;
}

function safeParse(text: string): unknown {
  try {
    return JSON.parse(text);
  } catch {
    return text;
  }
}

function firstValidationMessage(body: { errors?: Record<string, string[]> } | null): string | undefined {
  const errors = body?.errors;
  if (!errors) return undefined;
  const first = Object.values(errors).flat()[0];
  return first;
}

export const plantsApi = {
  list: () => request<Plant[]>("/plants"),
  get: (id: number) => request<Plant>(`/plants/${id}`),
  create: (input: PlantInput) =>
    request<Plant>("/plants", { method: "POST", body: JSON.stringify(input) }),
  update: (id: number, input: PlantInput) =>
    request<Plant>(`/plants/${id}`, { method: "PUT", body: JSON.stringify(input) }),
  remove: (id: number) => request<void>(`/plants/${id}`, { method: "DELETE" }),
  water: (id: number, details?: WaterDetails) =>
    request<Plant>(`/plants/${id}/water`, {
      method: "POST",
      body: JSON.stringify(details ?? {}),
    }),
  undoWater: (id: number) => request<Plant>(`/plants/${id}/water`, { method: "DELETE" }),
  bulkWater: (ids: number[]) =>
    request<{ requested: number; watered: number; skippedIds: number[] }>("/plants/bulk-water", {
      method: "POST",
      body: JSON.stringify({ ids }),
    }),
  uploadPhoto: async (id: number, file: File): Promise<Plant> => {
    const form = new FormData();
    form.append("file", file);
    const response = await fetch(`${API_BASE_URL}/plants/${id}/photo`, { method: "POST", body: form, headers: apiHeaders() });
    return unwrap<Plant>(response, `/plants/${id}/photo`);
  },
  wateringLogs: (id: number) => request<WateringLogEntry[]>(`/plants/${id}/watering-logs`),
  careTasks: (id: number) => request<CareTask[]>(`/plants/${id}/care-tasks`),
  addCareTask: (id: number, input: { type: CareTaskType; intervalDays: number; reduceInWinter?: boolean }) =>
    request<CareTask>(`/plants/${id}/care-tasks`, { method: "POST", body: JSON.stringify(input) }),
  deleteCareTask: (id: number, taskId: number) =>
    request<void>(`/plants/${id}/care-tasks/${taskId}`, { method: "DELETE" }),
  markCareTaskDone: (id: number, type: CareTaskType) =>
    request<CareTask>(`/plants/${id}/care-tasks/${type}/done`, { method: "POST", body: JSON.stringify({}) }),
  snooze: (id: number, days: number) =>
    request<Plant>(`/plants/${id}/snooze`, { method: "POST", body: JSON.stringify({ days }) }),
  clearSnooze: (id: number) => request<Plant>(`/plants/${id}/snooze`, { method: "DELETE" }),
  snoozeAll: (days: number) =>
    request<{ snoozedPlants: number }>(`/plants/snooze-all`, { method: "POST", body: JSON.stringify({ days }) }),
  soilWet: (id: number, days: number) =>
    request<Plant>(`/plants/${id}/soil-wet`, { method: "POST", body: JSON.stringify({ days }) }),
  clearSoilWet: (id: number) => request<Plant>(`/plants/${id}/soil-wet`, { method: "DELETE" }),
  journal: (id: number) => request<JournalEntry[]>(`/plants/${id}/journal`),
  addJournalEntry: async (id: number, input: { entryDate?: string; text?: string; file?: File | null }): Promise<JournalEntry> => {
    const form = new FormData();
    if (input.entryDate) form.append("entryDate", input.entryDate);
    if (input.text) form.append("text", input.text);
    if (input.file) form.append("file", input.file);
    const response = await fetch(`${API_BASE_URL}/plants/${id}/journal`, { method: "POST", body: form, headers: apiHeaders() });
    return unwrap<JournalEntry>(response, `/plants/${id}/journal`);
  },
  deleteJournalEntry: (id: number, entryId: number) =>
    request<void>(`/plants/${id}/journal/${entryId}`, { method: "DELETE" }),
  notes: (id: number) => request<PlantNote[]>(`/plants/${id}/notes`),
  addNote: (id: number, text: string) =>
    request<PlantNote>(`/plants/${id}/notes`, { method: "POST", body: JSON.stringify({ text }) }),
  updateNote: (id: number, noteId: number, text: string) =>
    request<PlantNote>(`/plants/${id}/notes/${noteId}`, { method: "PUT", body: JSON.stringify({ text }) }),
  deleteNote: (id: number, noteId: number) =>
    request<void>(`/plants/${id}/notes/${noteId}`, { method: "DELETE" }),
  restoreNote: (id: number, note: { createdAt: string; text: string; pinned: boolean }) =>
    request<PlantNote>(`/plants/${id}/notes/restore`, { method: "POST", body: JSON.stringify(note) }),
  setNotePinned: (id: number, noteId: number, pinned: boolean) =>
    request<PlantNote>(`/plants/${id}/notes/${noteId}/pin`, {
      method: "PUT",
      body: JSON.stringify({ pinned }),
    }),
  healthChecks: (id: number) => request<HealthCheckEntry[]>(`/plants/${id}/health-checks`),
  addHealthCheck: (id: number, input: { status: HealthStatus; note?: string }) =>
    request<Plant>(`/plants/${id}/health-checks`, { method: "POST", body: JSON.stringify(input) }),
  deviceWater: (id: number, durationMs?: number) =>
    request<unknown>(`/plants/${id}/device-water`, {
      method: "POST",
      body: JSON.stringify(durationMs ? { durationMs } : {}),
    }),
};

export const plantProfilesApi = {
  list: () => request<PlantProfile[]>("/plant-profiles"),
  create: (input: PlantProfileInput) =>
    request<PlantProfile>("/plant-profiles", { method: "POST", body: JSON.stringify(input) }),
  update: (id: number, input: PlantProfileInput) =>
    request<PlantProfile>(`/plant-profiles/${id}`, { method: "PUT", body: JSON.stringify(input) }),
};

export const roomsApi = {
  list: () => request<Room[]>("/rooms"),
  create: (input: RoomInput) =>
    request<Room>("/rooms", { method: "POST", body: JSON.stringify(input) }),
  update: (id: number, input: RoomInput) =>
    request<Room>(`/rooms/${id}`, { method: "PUT", body: JSON.stringify(input) }),
  remove: (id: number) => request<void>(`/rooms/${id}`, { method: "DELETE" }),
};

export const devicesApi = {
  list: () => request<Device[]>("/devices"),
  create: (input: DeviceInput) =>
    request<Device>("/devices", { method: "POST", body: JSON.stringify(input) }),
  update: (id: number, input: DeviceInput) =>
    request<Device>(`/devices/${id}`, { method: "PUT", body: JSON.stringify(input) }),
  remove: (id: number) => request<void>(`/devices/${id}`, { method: "DELETE" }),
};

export const referenceDataApi = {
  soilTypes: () => request<SoilTypeOption[]>("/reference-data/soil-types"),
};

export const dashboardApi = {
  get: () => request<Dashboard>("/dashboard"),
};

export const insightsApi = {
  get: () => request<Insights>("/insights"),
};

export const healthApi = {
  get: () => request<HealthResponse>("/health"),
  status: () => request<StatusInfo>("/status"),
};

export const notificationsApi = {
  sendTest: (message?: string) =>
    request<NotificationTestResult>("/notifications/test", {
      method: "POST",
      body: JSON.stringify({ message: message?.trim() || null }),
    }),
  runCheck: () => request<WateringCheckResult>("/notifications/run-check", { method: "POST" }),
};

export const vacationApi = {
  get: () => request<VacationInfo>("/vacation"),
  update: (input: VacationInput) =>
    request<VacationInfo>("/vacation", { method: "PUT", body: JSON.stringify(input) }),
};

export const backupApi = {
  exportUrl: `${API_BASE_URL}/export`,
  importDocument: (document: unknown) =>
    request<ImportResult>("/import", { method: "POST", body: JSON.stringify(document) }),
};
