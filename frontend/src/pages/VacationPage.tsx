import { useEffect, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { AlertTriangle, Droplets, Smartphone } from "lucide-react";
import { Link } from "react-router-dom";
import { Breadcrumbs } from "@/components/layout/Breadcrumbs";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Skeleton } from "@/components/ui/skeleton";
import { Switch } from "@/components/ui/switch";
import { useUpdateVacation, useVacation } from "@/hooks/useVacation";
import { formatDate, parseDateOnly } from "@/lib/dates";
import { touchButton, touchField } from "@/lib/ui";
import type {
  PassiveWateringChoice,
  PassiveWateringMethod,
  PassiveWateringOption,
  VacationPlanItem,
} from "@/api/types";

const TIP_KEYS = [
  "tipMove",
  "tipGroup",
  "tipHeat",
  "tipDrain",
  "tipSucculents",
  "tipBathtub",
  "tipNeighbor",
];

const NONE = "none";

type AidDraft = { method: PassiveWateringMethod; days: string };

export function VacationPage() {
  const { t, i18n } = useTranslation();
  const { data: vacation, isPending } = useVacation();
  const update = useUpdateVacation();
  const [enabled, setEnabled] = useState(false);
  const [departure, setDeparture] = useState("");
  const [returnDate, setReturnDate] = useState("");
  const [aids, setAids] = useState<Record<number, AidDraft>>({});

  useEffect(() => {
    if (!vacation) return;
    setEnabled(vacation.enabled);
    setDeparture(vacation.departureDate ? vacation.departureDate.slice(0, 10) : "");
    setReturnDate(vacation.returnDate ? vacation.returnDate.slice(0, 10) : "");
    const next: Record<number, AidDraft> = {};
    for (const choice of vacation.passiveWatering) {
      next[choice.plantId] = { method: choice.method, days: choice.days === null ? "" : String(choice.days) };
    }
    setAids(next);
  }, [vacation]);

  const datesInvalid =
    departure !== "" && returnDate !== "" && returnDate < departure;
  const canSave = departure !== "" && returnDate !== "" && !datesInvalid && !update.isPending;

  function handleToggle(checked: boolean) {
    setEnabled(checked);
    if (!checked) {
      update.mutate({ enabled: false, passiveWatering: aidsToChoices(aids) });
    }
  }

  function handleSave() {
    if (!canSave) return;
    update.mutate({
      enabled: true,
      departureDate: departure,
      returnDate,
      passiveWatering: aidsToChoices(aids),
    });
  }

  function setAid(plantId: number, draft: AidDraft | null) {
    setAids((current) => {
      const next = { ...current };
      if (draft === null) delete next[plantId];
      else next[plantId] = draft;
      return next;
    });
  }

  const plan = vacation?.plan ?? [];
  const waterItems = useMemo(
    () => plan.filter((i) => i.action === "PreWater" || i.action === "PreWaterAtRisk"),
    [plan],
  );
  const fineCount = plan.filter((i) => i.action === "NoAction").length;
  const unscheduledCount = useMemo(
    () => plan.filter((i) => i.action === "NotScheduled").length,
    [plan],
  );
  const options = vacation?.passiveOptions ?? [];

  const daysUntilDeparture = useMemo(() => {
    if (!vacation?.departureDate) return null;
    const start = new Date();
    start.setHours(0, 0, 0, 0);
    return Math.round((parseDateOnly(vacation.departureDate).getTime() - start.getTime()) / 86_400_000);
  }, [vacation?.departureDate]);

  if (isPending) {
    return (
      <div className="space-y-4">
        <Breadcrumbs
          items={[{ label: t("common.home"), to: "/" }, { label: t("vacation.title") }]}
        />
        <h1 className="text-3xl font-bold">{t("vacation.title")}</h1>
        <Skeleton className="h-32 w-full" />
      </div>
    );
  }

  return (
    <div className="space-y-4">
      <Breadcrumbs items={[{ label: t("common.home"), to: "/" }, { label: t("vacation.title") }]} />
      <h1 className="text-3xl font-bold">{t("vacation.title")}</h1>

      <Card>
        <CardHeader>
          <CardTitle>{t("vacation.switch")}</CardTitle>
          <CardDescription>{t("vacation.intro")}</CardDescription>
        </CardHeader>
        <CardContent className="flex items-center gap-3">
          <Switch
            id="vacation-enabled"
            checked={enabled}
            onCheckedChange={handleToggle}
            aria-label={t("vacation.switch")}
          />
          <Label htmlFor="vacation-enabled" className="cursor-pointer">
            {enabled ? t("vacation.on") : t("vacation.off")}
          </Label>
        </CardContent>
      </Card>

      {enabled && (
        <Card>
          <CardHeader>
            <CardTitle>{t("vacation.datesTitle")}</CardTitle>
            <CardDescription>{t("vacation.datesHint")}</CardDescription>
          </CardHeader>
          <CardContent className="space-y-4">
            <div className="flex flex-wrap items-end gap-4">
              <div className="space-y-2">
                <Label htmlFor="vacation-departure">{t("vacation.departure")}</Label>
                <Input
                  id="vacation-departure"
                  type="date"
                  value={departure}
                  onChange={(event) => setDeparture(event.target.value)}
                  className={`w-full sm:w-48 ${touchField}`}
                />
              </div>
              <div className="space-y-2">
                <Label htmlFor="vacation-return">{t("vacation.return")}</Label>
                <Input
                  id="vacation-return"
                  type="date"
                  value={returnDate}
                  onChange={(event) => setReturnDate(event.target.value)}
                  className={`w-full sm:w-48 ${touchField}`}
                />
              </div>
              <Button onClick={handleSave} disabled={!canSave} className={touchButton}>
                {update.isPending ? t("vacation.saving") : t("vacation.save")}
              </Button>
            </div>
            {datesInvalid && (
              <p className="text-sm text-destructive" role="alert">
                {t("vacation.orderError")}
              </p>
            )}
            {vacation && (vacation.phase === "Planned" || vacation.phase === "Active") && (
              <p className="text-sm text-muted-foreground" role="status">
                {vacation.phase === "Planned" &&
                  t("vacation.plannedBanner", { count: daysUntilDeparture ?? 0 })}
                {vacation.phase === "Active" &&
                  t("vacation.activeBanner", {
                    date: formatDate(vacation.returnDate, i18n.language),
                  })}
              </p>
            )}
            {vacation?.phase === "Ended" && (
              <p className="text-sm text-muted-foreground" role="status">
                {t("vacation.endedBanner")}
              </p>
            )}
          </CardContent>
        </Card>
      )}

      {enabled &&
        vacation &&
        (vacation.phase === "Planned" || vacation.phase === "Active") &&
        vacation.preWaterDay && (
          <Card>
            <CardHeader>
              <CardTitle>
                {daysUntilDeparture !== null && daysUntilDeparture <= 1
                  ? t("vacation.planTitleNow", { count: waterItems.length })
                  : t("vacation.planTitle", {
                      count: waterItems.length,
                      date: formatDate(vacation.preWaterDay, i18n.language),
                    })}
              </CardTitle>
              <CardDescription>{t("vacation.aidsHint")}</CardDescription>
              {vacation.dryingPercent !== null && vacation.dryingPercent !== 0 && (
                <CardDescription>
                  {vacation.dryingPercent > 0
                    ? t("vacation.dryingFaster", { percent: vacation.dryingPercent })
                    : t("vacation.dryingSlower", { percent: -vacation.dryingPercent })}
                </CardDescription>
              )}
            </CardHeader>
            <CardContent className="space-y-4">
              {waterItems.length === 0 ? (
                <p className="text-sm text-muted-foreground">{t("vacation.nothingToWater")}</p>
              ) : (
                <ul className="grid gap-3 sm:grid-cols-2">
                  {waterItems.map((item) => (
                    <VacationPlanCard
                      key={item.plantId}
                      item={item}
                      options={options}
                      aid={aids[item.plantId]}
                      onAidChange={(draft) => setAid(item.plantId, draft)}
                    />
                  ))}
                </ul>
              )}
              <p className="text-sm text-muted-foreground">
                {t("vacation.fineCount", { count: fineCount })}
                {unscheduledCount > 0 && ` ${t("vacation.noScheduleCount", { count: unscheduledCount })}`}
              </p>
            </CardContent>
          </Card>
        )}

      {enabled && (
        <Card>
          <CardHeader>
            <CardTitle>{t("vacation.tipsTitle")}</CardTitle>
          </CardHeader>
          <CardContent>
            <ul className="list-disc space-y-2 pl-5 text-sm">
              {TIP_KEYS.map((key) => (
                <li key={key}>{t(`vacation.${key}`)}</li>
              ))}
            </ul>
          </CardContent>
        </Card>
      )}
    </div>
  );
}

function aidsToChoices(aids: Record<number, AidDraft>): PassiveWateringChoice[] {
  return Object.entries(aids).map(([plantId, draft]) => ({
    plantId: Number(plantId),
    method: draft.method,
    days: draft.days === "" ? null : Number(draft.days),
  }));
}

function VacationPlanCard({
  item,
  options,
  aid,
  onAidChange,
}: {
  item: VacationPlanItem;
  options: PassiveWateringOption[];
  aid: AidDraft | undefined;
  onAidChange: (draft: AidDraft | null) => void;
}) {
  const { t, i18n } = useTranslation();
  const locale = i18n.language;
  const atRisk = item.action === "PreWaterAtRisk";

  return (
    <li>
      <Card>
        <CardContent className="space-y-1 p-4">
          <div className="flex flex-wrap items-center gap-2">
            <Link to={`/plants/${item.plantId}`} className="font-medium underline-offset-4 hover:underline">
              {item.nickName}
            </Link>
            {item.roomName && <span className="text-sm text-muted-foreground">({item.roomName})</span>}
            {atRisk && (
              <Badge variant="destructive" className="gap-1">
                <AlertTriangle className="size-3.5" aria-hidden />
                {t("vacation.atRisk", { count: item.shortfallDays ?? 1 })}
              </Badge>
            )}
          </div>
          <p className="flex items-center gap-1.5 text-sm">
            <Droplets className="size-4 shrink-0 text-primary" aria-hidden />
            {item.amountMilliliters !== null
              ? t("vacation.amount", { count: item.amountMilliliters })
              : t("vacation.deepWater")}
            {item.nextDueDate && (
              <span className="text-muted-foreground">
                · {t("vacation.dueWhileAway", { date: formatDate(item.nextDueDate, locale) })}
              </span>
            )}
          </p>
          {item.dryToleranceDays !== null && (
            <p className="text-xs text-muted-foreground">
              {t("vacation.tolerates", { count: item.dryToleranceDays })}
              {item.toleranceEstimated && ` ${t("vacation.toleranceTypical")}`}
            </p>
          )}
          {item.coveredUntil && (
            <p className="text-xs text-muted-foreground">
              {t("vacation.coversUntil", { date: formatDate(item.coveredUntil, locale) })}
            </p>
          )}
          <div className="flex flex-wrap items-end gap-2 pt-1">
            <div className="space-y-1">
              <Label htmlFor={`aid-${item.plantId}`}>
                {t("vacation.aidLabel")}
              </Label>
              <Select
                value={aid?.method ?? NONE}
                onValueChange={(value) =>
                  value === NONE
                    ? onAidChange(null)
                    : onAidChange({ method: value as PassiveWateringMethod, days: aid?.days ?? "" })
                }
              >
                <SelectTrigger id={`aid-${item.plantId}`} className={`w-44 ${touchField}`}>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value={NONE}>{t("vacation.aidNone")}</SelectItem>
                  {options.map((option) => (
                    <SelectItem key={option.method} value={option.method}>
                      {t(`vacation.method.${option.method}`)} · {t("vacation.aidDefaultDays", {
                        count: option.defaultDays,
                      })}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
            {aid && (
              <div className="space-y-1">
                <Label htmlFor={`aid-days-${item.plantId}`}>
                  {t("vacation.aidDays")}
                </Label>
                <Input
                  id={`aid-days-${item.plantId}`}
                  type="number"
                  min={1}
                  placeholder={String(
                    options.find((o) => o.method === aid.method)?.defaultDays ?? "",
                  )}
                  value={aid.days}
                  onChange={(event) => onAidChange({ ...aid, days: event.target.value })}
                  className={`w-24 ${touchField}`}
                />
              </div>
            )}
          </div>
          {item.hasDevice && (
            <p className="flex items-center gap-1.5 text-xs text-muted-foreground">
              <Smartphone className="size-3.5" aria-hidden />
              {t("vacation.deviceNote")}
            </p>
          )}
        </CardContent>
      </Card>
    </li>
  );
}

export default VacationPage;
