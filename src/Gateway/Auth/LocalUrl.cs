namespace Gateway.Auth;

// /bff/login and /bff/logout take a caller-supplied returnUrl and hand it to
// the auth handler as the post-login/post-logout redirect target. Without
// this check, `?returnUrl=http://evil.example` (or a protocol-relative
// `//evil.example`) turns a trusted MicroMart link into an open redirector -
// the browser lands on an attacker's origin right after a real, successful
// MicroMart login/logout, which is exactly what makes open-redirect links
// effective for phishing (CWE-601).
public static class LocalUrl
{
    public static string OrDefault(string? returnUrl, string fallback = "/")
    {
        if (string.IsNullOrEmpty(returnUrl) || returnUrl[0] != '/')
        {
            return fallback;
        }

        // "/foo" is a same-origin path; "//evil.example" and "/\evil.example"
        // are protocol-relative URLs that browsers still treat as absolute.
        if (returnUrl.Length > 1 && (returnUrl[1] == '/' || returnUrl[1] == '\\'))
        {
            return fallback;
        }

        return returnUrl;
    }
}
