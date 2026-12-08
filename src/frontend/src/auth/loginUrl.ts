/** `/auth/login` with the page to come back to (AUTH-040, AUTH-041). */
export function loginUrl(returnUrl = "/", selectAccount = false) {
  const query = new URLSearchParams({ returnUrl });
  if (selectAccount) {
    query.set("selectAccount", "true");
  }
  return `/auth/login?${query.toString()}`;
}
