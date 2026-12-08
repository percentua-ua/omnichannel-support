import { useRootApi } from "@/api/ApiProvider";

/** AUTH-044: downloads a protected file with the access token (a plain link could not send it). */
export function useDownload() {
  const api = useRootApi();
  return async (path: string, fileName: string) => {
    const url = URL.createObjectURL(await api.blob(path));
    const link = document.createElement("a");
    link.href = url;
    link.download = fileName;
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 10_000);
  };
}
