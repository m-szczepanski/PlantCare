import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { vacationApi } from "@/api/client";
import type { VacationInput } from "@/api/types";
import { toastError } from "@/lib/toast";
import { dashboardKeys } from "@/hooks/useDashboard";
import i18n from "@/i18n";

export const vacationKeys = {
  all: ["vacation"] as const,
};

export function useVacation() {
  return useQuery({
    queryKey: vacationKeys.all,
    queryFn: () => vacationApi.get(),
  });
}

export function useUpdateVacation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: VacationInput) => vacationApi.update(input),
    onSuccess: (vacation) => {
      queryClient.setQueryData(vacationKeys.all, vacation);
      queryClient.invalidateQueries({ queryKey: dashboardKeys.all });
      if (vacation.enabled) {
        toast.success(i18n.t("toasts.vacationSaved"), {
          description: i18n.t("toasts.vacationSavedDesc"),
        });
      } else {
        toast.success(i18n.t("toasts.vacationOff"), {
          description: i18n.t("toasts.vacationOffDesc"),
        });
      }
    },
    onError: (error) => toastError(i18n.t("toasts.vacationSaveFailed"), error),
  });
}
