import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  output: "standalone",
  async rewrites() {
    if (process.env.NODE_ENV !== "development") return [];
    return [
      {
        source: "/api/:path*",
        destination: "http://127.0.0.1:5080/api/:path*",
      },
      {
        source: "/auth/:path*",
        destination: "http://127.0.0.1:5080/auth/:path*",
      },
    ];
  },
};

export default nextConfig;
