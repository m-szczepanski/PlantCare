import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, screen, waitFor } from "@testing-library/react";
import { vacationApi } from "@/api/client";
import type { VacationInfo } from "@/api/types";
import VacationPage from "@/pages/VacationPage";
import { renderWithProviders } from "@/test/render";

vi.mock("@/api/client", () => ({
  vacationApi: { get: vi.fn(), update: vi.fn() },
  ApiError: class ApiError extends Error {},
}));

function isoDay(offsetDays: number): string {
  const date = new Date();
  date.setUTCHours(0, 0, 0, 0);
  date.setUTCDate(date.getUTCDate() + offsetDays);
  return date.toISOString().slice(0, 10);
}

const off: VacationInfo = {
  enabled: false,
  phase: "Off",
  departureDate: null,
  returnDate: null,
  lengthDays: null,
  preWaterDay: null,
  dryingPercent: null,
  plan: [],
  passiveOptions: [],
  passiveWatering: [],
};

const passiveOptions = [
  { method: "DripBag" as const, defaultDays: 10 },
  { method: "WickingRope" as const, defaultDays: 14 },
  { method: "TerracottaSpike" as const, defaultDays: 12 },
  { method: "CapillaryMat" as const, defaultDays: 7 },
];

const planned: VacationInfo = {
  enabled: true,
  phase: "Planned",
  departureDate: `${isoDay(5)}T00:00:00`,
  returnDate: `${isoDay(12)}T00:00:00`,
  lengthDays: 8,
  preWaterDay: `${isoDay(4)}T00:00:00`,
  dryingPercent: -9,
  passiveOptions,
  passiveWatering: [],
  plan: [
    {
      plantId: 1,
      nickName: "Monstera",
      roomName: "Living room",
      action: "PreWater",
      waterOn: `${isoDay(4)}T00:00:00`,
      amountMilliliters: 425,
      coveredUntil: `${isoDay(13)}T00:00:00`,
      shortfallDays: null,
      nextDueDate: `${isoDay(3)}T00:00:00`,
      dueMessage: "3 days until due",
      hasDevice: false,
      passiveWateringMethod: null,
      passiveWateringDays: null,
      dryToleranceDays: 11,
      toleranceEstimated: true,
    },
    {
      plantId: 2,
      nickName: "Pilea",
      roomName: null,
      action: "PreWaterAtRisk",
      waterOn: `${isoDay(4)}T00:00:00`,
      amountMilliliters: null,
      coveredUntil: `${isoDay(9)}T00:00:00`,
      shortfallDays: 3,
      nextDueDate: `${isoDay(2)}T00:00:00`,
      dueMessage: "2 days until due",
      hasDevice: true,
      passiveWateringMethod: null,
      passiveWateringDays: null,
      dryToleranceDays: 20,
      toleranceEstimated: false,
    },
    {
      plantId: 3,
      nickName: "Cactus",
      roomName: "Office",
      action: "NoAction",
      waterOn: null,
      amountMilliliters: null,
      coveredUntil: null,
      shortfallDays: null,
      nextDueDate: `${isoDay(30)}T00:00:00`,
      dueMessage: "30 days until due",
      hasDevice: false,
      passiveWateringMethod: null,
      passiveWateringDays: null,
      dryToleranceDays: 45,
      toleranceEstimated: true,
    },
  ],
};

beforeEach(() => {
  vi.mocked(vacationApi.get).mockReset().mockResolvedValue(off);
  vi.mocked(vacationApi.update).mockReset();
});

describe("VacationPage", () => {
  it("shows only the switch when vacation mode is off", async () => {
    renderWithProviders(<VacationPage />, { route: "/vacation" });

    expect(await screen.findByRole("switch")).not.toBeChecked();
    expect(screen.queryByLabelText("Departure date")).not.toBeInTheDocument();
    expect(screen.queryByText("Tips for a happy absence")).not.toBeInTheDocument();
  });

  it("reveals the trip form and tips when switched on", async () => {
    renderWithProviders(<VacationPage />, { route: "/vacation" });

    fireEvent.click(await screen.findByRole("switch"));

    expect(screen.getByLabelText("Departure date")).toBeInTheDocument();
    expect(screen.getByLabelText("Return date")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Save plan" })).toBeDisabled();
    expect(screen.getByText("Tips for a happy absence")).toBeInTheDocument();
  });

  it("saves the plan with both dates", async () => {
    vi.mocked(vacationApi.update).mockResolvedValue(planned);
    renderWithProviders(<VacationPage />, { route: "/vacation" });

    fireEvent.click(await screen.findByRole("switch"));
    fireEvent.change(screen.getByLabelText("Departure date"), { target: { value: isoDay(5) } });
    fireEvent.change(screen.getByLabelText("Return date"), { target: { value: isoDay(12) } });
    fireEvent.click(screen.getByRole("button", { name: "Save plan" }));

    await waitFor(() =>
      expect(vacationApi.update).toHaveBeenCalledWith({
        enabled: true,
        departureDate: isoDay(5),
        returnDate: isoDay(12),
        passiveWatering: [],
      }),
    );
  });

  it("rejects a return date before the departure date", async () => {
    renderWithProviders(<VacationPage />, { route: "/vacation" });

    fireEvent.click(await screen.findByRole("switch"));
    fireEvent.change(screen.getByLabelText("Departure date"), { target: { value: isoDay(5) } });
    fireEvent.change(screen.getByLabelText("Return date"), { target: { value: isoDay(2) } });

    expect(screen.getByRole("alert")).toHaveTextContent(
      "The return date must be on or after the departure date.",
    );
    expect(screen.getByRole("button", { name: "Save plan" })).toBeDisabled();
  });

  it("turns vacation mode off from the switch", async () => {
    vi.mocked(vacationApi.get).mockResolvedValue(planned);
    vi.mocked(vacationApi.update).mockResolvedValue(off);
    renderWithProviders(<VacationPage />, { route: "/vacation" });

    fireEvent.click(await screen.findByRole("switch"));

    await waitFor(() =>
      expect(vacationApi.update).toHaveBeenCalledWith({ enabled: false, passiveWatering: [] }),
    );
  });

  it("renders the pre-trip watering plan with amounts and risk flags", async () => {
    vi.mocked(vacationApi.get).mockResolvedValue(planned);
    renderWithProviders(<VacationPage />, { route: "/vacation" });

    expect(await screen.findByText("Monstera")).toBeInTheDocument();
    expect(screen.getByText(/425 ml/)).toBeInTheDocument();
    expect(screen.getAllByText(/would need water on/)).toHaveLength(2);
    expect(screen.getByText(/water until it drains/)).toBeInTheDocument();
    expect(screen.getByText("3 days short")).toBeInTheDocument();
    expect(screen.getByText(/1 plant is fine without water/)).toBeInTheDocument();
    expect(
      screen.getByText("Low light during your stay: pots dry about 9% slower than usual."),
    ).toBeInTheDocument();
    expect(screen.getByText(/Your watering device keeps this plant watered/)).toBeInTheDocument();
  });

  it("shows dry tolerance info per plant", async () => {
    vi.mocked(vacationApi.get).mockResolvedValue(planned);
    renderWithProviders(<VacationPage />, { route: "/vacation" });

    expect(await screen.findByText(/endures about 11 days without water/)).toBeInTheDocument();
    expect(screen.getByText(/endures about 20 days without water/)).toBeInTheDocument();
    // One is an estimate, the other a curated profile value.
    expect(screen.getAllByText(/typical for the species/)).toHaveLength(1);
  });

  it("assigns a watering aid and saves it with the plan", async () => {
    vi.mocked(vacationApi.get).mockResolvedValue(planned);
    vi.mocked(vacationApi.update).mockResolvedValue(planned);
    renderWithProviders(<VacationPage />, { route: "/vacation" });

    const picker = (await screen.findAllByRole("combobox", { name: "Watering aid" }))[0];
    fireEvent.click(picker);
    fireEvent.click(await screen.findByRole("option", { name: /Wicking rope/ }));

    fireEvent.change(screen.getByLabelText("Days of supply"), { target: { value: "12" } });
    fireEvent.click(screen.getByRole("button", { name: "Save plan" }));

    await waitFor(() =>
      expect(vacationApi.update).toHaveBeenCalledWith(
        expect.objectContaining({
          passiveWatering: [{ plantId: 1, method: "WickingRope", days: 12 }],
        }),
      ),
    );
  });

  it("prefers the default days when the override is left empty", async () => {
    vi.mocked(vacationApi.get).mockResolvedValue(planned);
    vi.mocked(vacationApi.update).mockResolvedValue(planned);
    renderWithProviders(<VacationPage />, { route: "/vacation" });

    const picker = (await screen.findAllByRole("combobox", { name: "Watering aid" }))[0];
    fireEvent.click(picker);
    fireEvent.click(await screen.findByRole("option", { name: /Drip bottle/ }));
    fireEvent.click(screen.getByRole("button", { name: "Save plan" }));

    await waitFor(() =>
      expect(vacationApi.update).toHaveBeenCalledWith(
        expect.objectContaining({
          passiveWatering: [{ plantId: 1, method: "DripBag", days: null }],
        }),
      ),
    );
  });

  it("renders previously stored aids on reload", async () => {
    vi.mocked(vacationApi.get).mockResolvedValue({
      ...planned,
      passiveWatering: [{ plantId: 1, method: "CapillaryMat", days: 5 }],
    });
    renderWithProviders(<VacationPage />, { route: "/vacation" });

    const picker = (await screen.findAllByRole("combobox", { name: "Watering aid" }))[0];
    expect(picker).toHaveTextContent("Capillary mat");
    expect(screen.getByLabelText("Days of supply")).toHaveValue(5);
  });
});
