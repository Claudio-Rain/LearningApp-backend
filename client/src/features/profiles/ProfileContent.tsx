import { Box, Tab, Tabs } from "@mui/material";
import { SyntheticEvent, useState } from "react";
import ProfilePhotos from "./ProfilePhotos";
import ProfileFollowings from "./ProfileFollowings";

export default function ProfileContent() {
  const [value, setValue] = useState(0);

  const handleChange = (_: SyntheticEvent, newValue: number) => {
    setValue(newValue);
  };

  const tabContent = [
    { label: "Photos", content: <ProfilePhotos /> },
    { label: "Followers", content: <ProfileFollowings activeTab={value} /> },
    { label: "Following", content: <ProfileFollowings activeTab={value} /> },
  ];

  return (
    <Box
      sx={{ display: "flex", flexDirection: "column"}}
    >
      <Tabs
        value={value}
        onChange={handleChange}
      >
        {tabContent.map((tab, index) => (
          <Tab key={index} label={tab.label} />
        ))}
      </Tabs>

      <Box>{tabContent[value].content}</Box>
    </Box>
  );
}
